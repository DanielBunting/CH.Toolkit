using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using ClickHouseSharp.Sql;
using LinqExpression = System.Linq.Expressions.Expression;

namespace ClickHouseSharp.Query;

internal class ClickHouseExpressionVisitor
{
    private readonly ColumnNamingConvention _naming;

    public ClickHouseExpressionVisitor(ColumnNamingConvention naming)
    {
        _naming = naming;
    }

    public SelectQueryNode Translate(LinqExpression expression)
    {
        var state = new QueryState();
        WalkExpression(expression, state);
        return state.Build();
    }

    private void WalkExpression(LinqExpression expr, QueryState state)
    {
        switch (expr)
        {
            case MethodCallExpression methodCall:
                // First process the source (recursive unwinding)
                if (methodCall.Arguments.Count > 0)
                    WalkExpression(methodCall.Arguments[0], state);
                HandleMethodCall(methodCall, state);
                break;

            case ConstantExpression constant:
                HandleTableMarker(constant, state);
                break;

            default:
                throw new NotSupportedException($"Unsupported expression type: {expr.NodeType}");
        }
    }

    private void HandleTableMarker(ConstantExpression constant, QueryState state)
    {
        if (constant.Value is null)
            return; // Skip null constants

        var valueType = constant.Value.GetType();

        // Check if it's a ClickHouseQuery<T> (EF-style root expression)
        if (valueType.IsGenericType && valueType.GetGenericTypeDefinition() == typeof(ClickHouseQuery<>))
        {
            var elementType = valueType.GetGenericArguments()[0];
            state.ElementType = elementType;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var tableFuncName = (string?)valueType.GetProperty("TableFunctionName", flags)?.GetValue(constant.Value);
            if (tableFuncName is not null)
            {
                var args = (string[])valueType.GetProperty("TableFunctionArgs", flags)!.GetValue(constant.Value)!;
                var argNodes = args.Select(a => (ExpressionNode)new RawExpressionNode(a)).ToArray();
                state.From = new FromClauseNode(new TableFunctionNode(tableFuncName, argNodes));
            }
            else
            {
                var database = (string?)valueType.GetProperty("Database", flags)?.GetValue(constant.Value);
                var tableName = (string?)valueType.GetProperty("TableName", flags)?.GetValue(constant.Value);

                if (database is null)
                    database = _naming.GetDatabaseName(elementType);
                tableName ??= _naming.GetTableName(elementType);

                state.From = new FromClauseNode(new TableRefNode(database, tableName));
            }
        }
        // Skip non-query constants (e.g., other IQueryable sources)
    }

    private void HandleMethodCall(MethodCallExpression methodCall, QueryState state)
    {
        var method = methodCall.Method;

        // ClickHouse extension methods
        if (method.DeclaringType == typeof(ClickHouseQueryExtensions))
        {
            HandleClickHouseExtension(method.Name, methodCall, state);
            return;
        }

        // Standard LINQ methods (Queryable or Enumerable)
        switch (method.Name)
        {
            case "Where":
                HandleWhere(methodCall, state);
                break;
            case "Select":
                HandleSelect(methodCall, state);
                break;
            case "OrderBy":
                HandleOrderBy(methodCall, state, SortDirection.Asc, clear: true);
                break;
            case "OrderByDescending":
                HandleOrderBy(methodCall, state, SortDirection.Desc, clear: true);
                break;
            case "ThenBy":
                HandleOrderBy(methodCall, state, SortDirection.Asc, clear: false);
                break;
            case "ThenByDescending":
                HandleOrderBy(methodCall, state, SortDirection.Desc, clear: false);
                break;
            case "GroupBy":
                HandleGroupBy(methodCall, state);
                break;
            case "Join":
                HandleJoin(methodCall, state);
                break;
            case "Take":
                HandleTake(methodCall, state);
                break;
            case "Skip":
                HandleSkip(methodCall, state);
                break;
            case "Distinct":
                state.Distinct = true;
                break;
            default:
                throw new NotSupportedException($"LINQ method not supported: {method.Name}");
        }
    }

    // ── Standard LINQ handlers ──

    private void HandleWhere(MethodCallExpression methodCall, QueryState state)
    {
        var predicate = ExtractLambda(methodCall.Arguments[1]);
        var condition = TranslateExpression(predicate.Body, state);
        state.Where = state.Where is null
            ? condition
            : new BinaryOpNode(state.Where, "AND", condition);
    }

    private void HandleSelect(MethodCallExpression methodCall, QueryState state)
    {
        var selector = ExtractLambda(methodCall.Arguments[1]);
        state.Columns.Clear();

        switch (selector.Body)
        {
            case NewExpression newExpr:
                TranslateNewExpression(newExpr, state);
                break;
            case MemberInitExpression memberInit:
                foreach (var binding in memberInit.Bindings.OfType<MemberAssignment>())
                {
                    var expr = TranslateExpression(binding.Expression, state);
                    var alias = _naming.GetColumnName(binding.Member.Name);
                    state.Columns.Add(new SelectExpressionNode(expr, alias));
                }
                break;
            default:
                var translated = TranslateExpression(selector.Body, state);
                state.Columns.Add(new SelectExpressionNode(translated));
                break;
        }
    }

    private void TranslateNewExpression(NewExpression newExpr, QueryState state)
    {
        for (var i = 0; i < newExpr.Arguments.Count; i++)
        {
            var expr = TranslateExpression(newExpr.Arguments[i], state);
            var memberName = newExpr.Members?[i].Name;
            string? alias = null;

            // Only add alias if it differs from a simple column ref
            if (memberName is not null)
            {
                var snakeAlias = _naming.GetColumnName(memberName);
                if (expr is not ColumnRefNode col || col.Column != snakeAlias)
                    alias = snakeAlias;
            }

            state.Columns.Add(new SelectExpressionNode(expr, alias));
        }
    }

    private void HandleOrderBy(MethodCallExpression methodCall, QueryState state, SortDirection direction, bool clear)
    {
        if (clear)
            state.OrderBy.Clear();

        var keySelector = ExtractLambda(methodCall.Arguments[1]);
        var expr = TranslateExpression(keySelector.Body, state);
        state.OrderBy.Add(new OrderByItemNode(expr, direction));
    }

    private void HandleGroupBy(MethodCallExpression methodCall, QueryState state)
    {
        var keySelector = ExtractLambda(methodCall.Arguments[1]);

        switch (keySelector.Body)
        {
            case NewExpression newExpr:
                foreach (var arg in newExpr.Arguments)
                    state.GroupBy.Add(TranslateExpression(arg, state));
                break;
            default:
                state.GroupBy.Add(TranslateExpression(keySelector.Body, state));
                break;
        }
    }

    private void HandleJoin(MethodCallExpression methodCall, QueryState state)
    {
        // Join(outer, inner, outerKeySelector, innerKeySelector, resultSelector)
        // Arguments: [0]=outer, [1]=inner, [2]=outerKey, [3]=innerKey, [4]=result
        var innerSource = methodCall.Arguments[1];
        var outerKeySelector = ExtractLambda(methodCall.Arguments[2]);
        var innerKeySelector = ExtractLambda(methodCall.Arguments[3]);
        var resultSelector = ExtractLambda(methodCall.Arguments[4]);

        // Resolve inner table
        var innerState = new QueryState();
        WalkExpression(innerSource, innerState);
        var innerFrom = innerState.From?.Source ?? throw new InvalidOperationException("Inner join source has no FROM clause.");

        // Build ON condition
        var outerKey = TranslateExpression(outerKeySelector.Body, state);
        var innerKey = TranslateExpressionWithTableContext(innerKeySelector.Body, innerState);
        var onCondition = new BinaryOpNode(outerKey, "=", innerKey);

        state.Joins.Add(new JoinClauseNode(JoinType.Inner, innerFrom, onCondition));

        // Handle result selector (affects SELECT columns)
        if (resultSelector.Body is NewExpression resultNew)
            TranslateNewExpression(resultNew, state);
    }

    private void HandleTake(MethodCallExpression methodCall, QueryState state)
    {
        var count = EvaluateConstant<int>(methodCall.Arguments[1]);
        if (state.Limit is not null)
            state.Limit = state.Limit with { Count = new LiteralNode(count, LiteralType.Integer) };
        else
            state.Limit = new LimitClauseNode(new LiteralNode(count, LiteralType.Integer));
    }

    private void HandleSkip(MethodCallExpression methodCall, QueryState state)
    {
        var offset = EvaluateConstant<int>(methodCall.Arguments[1]);
        if (state.Limit is not null)
            state.Limit = state.Limit with { Offset = new LiteralNode(offset, LiteralType.Integer) };
        else
            state.Limit = new LimitClauseNode(
                new LiteralNode(int.MaxValue, LiteralType.Integer),
                new LiteralNode(offset, LiteralType.Integer));
    }

    // ── ClickHouse extension handlers ──

    private void HandleClickHouseExtension(string methodName, MethodCallExpression methodCall, QueryState state)
    {
        switch (methodName)
        {
            case "Prewhere":
            {
                var predicate = ExtractLambda(methodCall.Arguments[1]);
                var condition = TranslateExpression(predicate.Body, state);
                state.Prewhere = state.Prewhere is null
                    ? condition
                    : new BinaryOpNode(state.Prewhere, "AND", condition);
                break;
            }

            case "Final":
                if (state.From is null)
                    throw new InvalidOperationException("Cannot apply FINAL without a FROM clause.");
                state.From = state.From with { Final = true };
                break;

            case "Sample":
            {
                if (state.From is null)
                    throw new InvalidOperationException("Cannot apply SAMPLE without a FROM clause.");
                var fraction = EvaluateConstant<double>(methodCall.Arguments[1]);
                var sample = new SampleClauseNode(new LiteralNode(fraction, LiteralType.Float));
                if (methodCall.Arguments.Count > 2)
                {
                    var offset = EvaluateConstant<double>(methodCall.Arguments[2]);
                    sample = sample with { Offset = new LiteralNode(offset, LiteralType.Float) };
                }
                state.From = state.From with { Sample = sample };
                break;
            }

            case "LimitBy":
            {
                var count = EvaluateConstant<int>(methodCall.Arguments[1]);
                var keySelector = ExtractLambda(methodCall.Arguments[2]);
                var byExpr = TranslateExpression(keySelector.Body, state);
                state.LimitBy = new LimitByClauseNode(
                    new LiteralNode(count, LiteralType.Integer),
                    [byExpr]);
                break;
            }

            case "WithTotals":
                state.GroupByModifier = GroupByModifier.WithTotals;
                break;

            case "WithRollup":
                state.GroupByModifier = GroupByModifier.WithRollup;
                break;

            case "WithCube":
                state.GroupByModifier = GroupByModifier.WithCube;
                break;

            case "ArrayJoin":
            {
                var colSelector = ExtractLambda(methodCall.Arguments[1]);
                var col = TranslateExpression(colSelector.Body, state);
                state.ArrayJoin = new ArrayJoinClauseNode([col]);
                break;
            }

            case "LeftArrayJoin":
            {
                var colSelector = ExtractLambda(methodCall.Arguments[1]);
                var col = TranslateExpression(colSelector.Body, state);
                state.ArrayJoin = new ArrayJoinClauseNode([col], Left: true);
                break;
            }

            case "Setting":
            {
                var key = EvaluateConstant<string>(methodCall.Arguments[1]);
                var value = EvaluateConstant<string>(methodCall.Arguments[2]);
                state.Settings.Add(new SettingNode(key, value));
                break;
            }

            case "DistinctOn":
            {
                state.Distinct = true;
                var keySelector = ExtractLambda(methodCall.Arguments[1]);
                var expr = TranslateExpression(keySelector.Body, state);
                state.DistinctOn ??= [];
                state.DistinctOn.Add(expr);
                break;
            }

            default:
                throw new NotSupportedException($"ClickHouse extension not supported: {methodName}");
        }
    }

    // ── Expression translation ──

    private ExpressionNode TranslateExpression(LinqExpression expr, QueryState state)
    {
        return expr switch
        {
            BinaryExpression binary => TranslateBinary(binary, state),
            MemberExpression member => TranslateMember(member, state),
            MethodCallExpression methodCall => TranslateMethodCall(methodCall, state),
            ConstantExpression constant => TranslateConstantValue(constant.Value),
            UnaryExpression unary => TranslateUnary(unary, state),
            NewExpression newExpr => TranslateNewToTuple(newExpr, state),
            ConditionalExpression conditional => TranslateConditional(conditional, state),
            NewArrayExpression newArray => new ArrayNode(newArray.Expressions.Select(e => TranslateExpression(e, state)).ToArray()),
            ParameterExpression => new StarNode(), // standalone parameter = all columns
            _ => throw new NotSupportedException($"Expression type not supported: {expr.NodeType} ({expr.GetType().Name})")
        };
    }

    private ExpressionNode TranslateExpressionWithTableContext(LinqExpression expr, QueryState innerState)
    {
        // For inner join keys, translate as if in inner table context
        return TranslateExpression(expr, innerState);
    }

    private ExpressionNode TranslateBinary(BinaryExpression binary, QueryState state)
    {
        // Handle null comparisons: x == null → x IS NULL
        if (binary.NodeType == ExpressionType.Equal && IsNullConstant(binary.Right))
            return new FunctionCallNode("isNull", [TranslateExpression(binary.Left, state)]);
        if (binary.NodeType == ExpressionType.Equal && IsNullConstant(binary.Left))
            return new FunctionCallNode("isNull", [TranslateExpression(binary.Right, state)]);
        if (binary.NodeType == ExpressionType.NotEqual && IsNullConstant(binary.Right))
            return new FunctionCallNode("isNotNull", [TranslateExpression(binary.Left, state)]);
        if (binary.NodeType == ExpressionType.NotEqual && IsNullConstant(binary.Left))
            return new FunctionCallNode("isNotNull", [TranslateExpression(binary.Right, state)]);

        var left = TranslateExpression(binary.Left, state);
        var right = TranslateExpression(binary.Right, state);

        var op = binary.NodeType switch
        {
            ExpressionType.Equal => "=",
            ExpressionType.NotEqual => "!=",
            ExpressionType.GreaterThan => ">",
            ExpressionType.GreaterThanOrEqual => ">=",
            ExpressionType.LessThan => "<",
            ExpressionType.LessThanOrEqual => "<=",
            ExpressionType.AndAlso => "AND",
            ExpressionType.OrElse => "OR",
            ExpressionType.Add => "+",
            ExpressionType.Subtract => "-",
            ExpressionType.Multiply => "*",
            ExpressionType.Divide => "/",
            ExpressionType.Modulo => "%",
            _ => throw new NotSupportedException($"Binary operator not supported: {binary.NodeType}")
        };

        return new BinaryOpNode(left, op, right);
    }

    private ExpressionNode TranslateMember(MemberExpression member, QueryState state)
    {
        // IGrouping<TKey, TElement>.Key → group key column(s)
        if (member.Member.Name == "Key" && member.Expression is ParameterExpression paramExpr &&
            IsGroupingType(paramExpr.Type))
        {
            // Return the group key — if single column, return it; if multiple, return first
            if (state.GroupBy.Count == 1)
                return state.GroupBy[0];
            return state.GroupBy[0]; // For multi-key, this returns the first; new { } handles individual keys
        }

        // g.Key.Property (multi-key grouping via anonymous type)
        if (member.Expression is MemberExpression { Member.Name: "Key" } keyMember &&
            keyMember.Expression is ParameterExpression keyParam &&
            IsGroupingType(keyParam.Type))
        {
            var columnName = _naming.GetColumnName(member.Member);
            return new ColumnRefNode(columnName);
        }

        // Parameter member access: x.Foo → column reference
        if (member.Expression is ParameterExpression)
        {
            var columnName = _naming.GetColumnName(member.Member);
            return new ColumnRefNode(columnName);
        }

        // g.First().Property → column reference (accessing element in grouping context)
        if (member.Expression is MethodCallExpression { Method.Name: "First" or "FirstOrDefault" } firstCall)
        {
            // Check if the First() is on a grouping parameter
            if (firstCall.Arguments.Count > 0 && firstCall.Arguments[0] is ParameterExpression firstParam &&
                IsGroupingType(firstParam.Type))
            {
                var columnName = _naming.GetColumnName(member.Member);
                return new ColumnRefNode(columnName);
            }
            // Instance call: g.First()
            if (firstCall.Object is ParameterExpression objParam && IsGroupingType(objParam.Type))
            {
                var columnName = _naming.GetColumnName(member.Member);
                return new ColumnRefNode(columnName);
            }
        }

        // Nested member on parameter: x.Foo.Bar (e.g. DateTime properties)
        if (member.Expression is MemberExpression innerMember &&
            innerMember.Expression is ParameterExpression)
        {
            var inner = TranslateExpression(member.Expression, state);
            return TranslateDateTimeMember(member.Member.Name, inner)
                ?? TranslateStringMember(member.Member.Name, inner)
                ?? throw new NotSupportedException($"Nested member not supported: {member.Member.Name}");
        }

        // DateTime property on expression
        if (member.Expression is not null && member.Member.DeclaringType == typeof(DateTime))
        {
            var inner = TranslateExpression(member.Expression, state);
            return TranslateDateTimeMember(member.Member.Name, inner)
                ?? throw new NotSupportedException($"DateTime member not supported: {member.Member.Name}");
        }

        // String.Length
        if (member.Expression is not null &&
            member.Member.DeclaringType == typeof(string) &&
            member.Member.Name == "Length")
        {
            var inner = TranslateExpression(member.Expression, state);
            return new FunctionCallNode("length", [inner]);
        }

        // Static DateTime properties
        if (member.Member.DeclaringType == typeof(DateTime) && member.Expression is null)
        {
            return member.Member.Name switch
            {
                "Now" => new FunctionCallNode("now", []),
                "Today" or "UtcNow" => new FunctionCallNode("now", []),
                _ => TranslateConstantValue(EvaluateExpression(member))
            };
        }

        // Captured variable / closure
        return TranslateConstantValue(EvaluateExpression(member));
    }

    private static ExpressionNode? TranslateDateTimeMember(string memberName, ExpressionNode inner)
    {
        return memberName switch
        {
            "Date" => new FunctionCallNode("toDate", [inner]),
            "Year" => new FunctionCallNode("toYear", [inner]),
            "Month" => new FunctionCallNode("toMonth", [inner]),
            "Day" => new FunctionCallNode("toDayOfMonth", [inner]),
            "Hour" => new FunctionCallNode("toHour", [inner]),
            "Minute" => new FunctionCallNode("toMinute", [inner]),
            "Second" => new FunctionCallNode("toSecond", [inner]),
            "DayOfWeek" => new FunctionCallNode("toDayOfWeek", [inner]),
            "DayOfYear" => new FunctionCallNode("toDayOfYear", [inner]),
            _ => null
        };
    }

    private static ExpressionNode? TranslateStringMember(string memberName, ExpressionNode inner)
    {
        return memberName switch
        {
            "Length" => new FunctionCallNode("length", [inner]),
            _ => null
        };
    }

    private ExpressionNode TranslateMethodCall(MethodCallExpression methodCall, QueryState state)
    {
        // ChWindow extension methods (OVER clause)
        if (methodCall.Method.DeclaringType == typeof(ChWindow))
            return TranslateWindowFunction(methodCall, state);

        // Ch.* function stubs
        if (methodCall.Method.DeclaringType == typeof(Ch))
            return TranslateChFunction(methodCall, state);

        // String instance methods
        if (methodCall.Object is not null && methodCall.Method.DeclaringType == typeof(string))
            return TranslateStringMethod(methodCall, state);

        // Math static methods
        if (methodCall.Method.DeclaringType == typeof(Math))
            return TranslateMathMethod(methodCall, state);

        // Enumerable/Queryable.Contains → IN
        if (methodCall.Method.Name == "Contains")
            return TranslateContains(methodCall, state);

        // Aggregate methods on IGrouping (Count, Sum, etc.)
        if (IsAggregateMethod(methodCall))
            return TranslateAggregate(methodCall, state);

        // DateTime instance methods
        if (methodCall.Object is not null && methodCall.Method.DeclaringType == typeof(DateTime))
            return TranslateDateTimeMethod(methodCall, state);

        // ToString()
        if (methodCall.Method.Name == "ToString" && methodCall.Arguments.Count == 0)
        {
            var inner = TranslateExpression(methodCall.Object!, state);
            return new FunctionCallNode("toString", [inner]);
        }

        throw new NotSupportedException($"Method not supported: {methodCall.Method.DeclaringType?.Name}.{methodCall.Method.Name}");
    }

    private ExpressionNode TranslateChFunction(MethodCallExpression methodCall, QueryState state)
    {
        var methodName = methodCall.Method.Name;

        // Raw SQL escape hatch
        if (methodName is "Raw" or "RawCondition")
        {
            var sql = EvaluateConstant<string>(methodCall.Arguments[0]);
            return new RawExpressionNode(sql);
        }

        // Parameterized query
        if (methodName == "Param")
        {
            var paramName = EvaluateConstant<string>(methodCall.Arguments[0]);
            var clrType = methodCall.Method.GetGenericArguments()[0];
            var chType = Types.ClrTypeMapper.FromClr(clrType);
            return new ParameterNode(paramName, chType.ToSql());
        }

        // Generic aggregate escape hatch
        if (methodName == "Aggregate")
        {
            var funcName = EvaluateConstant<string>(methodCall.Arguments[0]);
            var restArgs = methodCall.Arguments.Skip(1).Select(a => TranslateExpression(a, state)).ToList();
            // If the second arg is a params object[], expand it
            if (restArgs.Count == 1 && restArgs[0] is ArrayNode arrayNode)
                return new FunctionCallNode(funcName, arrayNode.Elements.ToList());
            return new FunctionCallNode(funcName, restArgs);
        }

        // Map method name to CH function name (PascalCase → camelCase/lower)
        var functionName = methodName switch
        {
            "Uniq" => "uniq",
            "UniqExact" => "uniqExact",
            "ArgMin" => "argMin",
            "ArgMax" => "argMax",
            "Any" => "any",
            "AnyLast" => "anyLast",
            "GroupArray" => "groupArray",
            "GroupUniqArray" => "groupUniqArray",
            "Quantile" => "quantile",
            "CountIf" => "countIf",
            "SumIf" => "sumIf",
            "ToDate" => "toDate",
            "ToDateTime" => "toDateTime",
            "ToYYYYMM" => "toYYYYMM",
            "ToStartOfDay" => "toStartOfDay",
            "ToStartOfMonth" => "toStartOfMonth",
            "ToStartOfWeek" => "toStartOfWeek",
            "ToStartOfHour" => "toStartOfHour",
            "ToStartOfMinute" => "toStartOfMinute",
            "ToStartOfInterval" => "toStartOfInterval",
            "DateAdd" => "dateAdd",
            "DateSub" => "dateSub",
            "Now" => "now",
            "Today" => "today",
            "Yesterday" => "yesterday",
            "Cast" => "CAST",
            "ToString" => "toString",
            "ToInt32" => "toInt32",
            "ToInt64" => "toInt64",
            "ToFloat64" => "toFloat64",
            "Has" => "has",
            "Position" => "position",
            "Match" => "match",
            "Concat" => "concat",
            "CityHash64" => "cityHash64",
            "SipHash64" => "sipHash64",
            "If" => "if",
            "MultiIf" => "multiIf",
            "DictGet" => "dictGet",
            "DictGetOrDefault" => "dictGetOrDefault",
            "DictHas" => "dictHas",
            // Window functions
            "RowNumber" => "row_number",
            "Rank" => "rank",
            "DenseRank" => "dense_rank",
            "Ntile" => "ntile",
            "Lag" => "lag",
            "Lead" => "lead",
            "FirstValue" => "first_value",
            "LastValue" => "last_value",
            "NthValue" => "nth_value",
            // Aggregate combinators: -If
            "AvgIf" => "avgIf",
            "MinIf" => "minIf",
            "MaxIf" => "maxIf",
            "UniqIf" => "uniqIf",
            "UniqExactIf" => "uniqExactIf",
            // Aggregate combinators: -OrDefault
            "SumOrDefault" => "sumOrDefault",
            "AvgOrDefault" => "avgOrDefault",
            // Aggregate combinators: -State / -Merge
            "UniqState" => "uniqState",
            "SumState" => "sumState",
            "CountState" => "countState",
            "UniqMerge" => "uniqMerge",
            "SumMerge" => "sumMerge",
            "CountMerge" => "countMerge",
            _ => throw new NotSupportedException($"Ch function not supported: {methodName}")
        };

        // Zero-arg functions
        if (methodCall.Arguments.Count == 0)
            return new FunctionCallNode(functionName, []);

        var args = methodCall.Arguments.Select(a => TranslateExpression(a, state)).ToList();

        // DictGet/DictHas: first arg is string literal for dict name, wrap in quotes
        if (methodName is "DictGet" or "DictGetOrDefault" or "DictHas")
        {
            // First arg (dictName) should be a string constant → render as 'name'
            if (args[0] is LiteralNode { Type: LiteralType.String })
            {
                // Already a string literal, good
            }
        }

        return new FunctionCallNode(functionName, args);
    }

    private ExpressionNode TranslateWindowFunction(MethodCallExpression methodCall, QueryState state)
    {
        var methodName = methodCall.Method.Name;

        // First argument is the window function call result (e.g., Ch.RowNumber())
        var innerExpr = TranslateExpression(methodCall.Arguments[0], state);

        // The inner expression should be a FunctionCallNode from Ch.RowNumber(), etc.
        var functionCall = innerExpr as FunctionCallNode
            ?? throw new NotSupportedException("Window OVER clause requires a function call as the inner expression.");

        WindowSpecNode windowSpec;

        switch (methodName)
        {
            case "Over":
                windowSpec = new WindowSpecNode();
                break;
            case "OverPartitionBy":
            {
                var partKey = TranslateExpression(methodCall.Arguments[1], state);
                windowSpec = new WindowSpecNode(PartitionBy: [partKey]);
                break;
            }
            case "OverOrderBy":
            {
                var orderKey = TranslateExpression(methodCall.Arguments[1], state);
                windowSpec = new WindowSpecNode(OrderBy: [new OrderByItemNode(orderKey, SortDirection.Asc)]);
                break;
            }
            case "OverOrderByDesc":
            {
                var orderKey = TranslateExpression(methodCall.Arguments[1], state);
                windowSpec = new WindowSpecNode(OrderBy: [new OrderByItemNode(orderKey, SortDirection.Desc)]);
                break;
            }
            case "OverPartitionByOrderBy":
            {
                var partKey = TranslateExpression(methodCall.Arguments[1], state);
                var orderKey = TranslateExpression(methodCall.Arguments[2], state);
                windowSpec = new WindowSpecNode(
                    PartitionBy: [partKey],
                    OrderBy: [new OrderByItemNode(orderKey, SortDirection.Asc)]);
                break;
            }
            case "OverPartitionByOrderByDesc":
            {
                var partKey = TranslateExpression(methodCall.Arguments[1], state);
                var orderKey = TranslateExpression(methodCall.Arguments[2], state);
                windowSpec = new WindowSpecNode(
                    PartitionBy: [partKey],
                    OrderBy: [new OrderByItemNode(orderKey, SortDirection.Desc)]);
                break;
            }
            default:
                throw new NotSupportedException($"ChWindow method not supported: {methodName}");
        }

        return new WindowFunctionNode(functionCall, windowSpec);
    }

    private ExpressionNode TranslateStringMethod(MethodCallExpression methodCall, QueryState state)
    {
        var instance = TranslateExpression(methodCall.Object!, state);

        return methodCall.Method.Name switch
        {
            "Contains" => new BinaryOpNode(
                instance,
                "LIKE",
                ConcatLikePattern("%", methodCall.Arguments[0], "%", state)),
            "StartsWith" => new BinaryOpNode(
                instance,
                "LIKE",
                ConcatLikePattern(null, methodCall.Arguments[0], "%", state)),
            "EndsWith" => new BinaryOpNode(
                instance,
                "LIKE",
                ConcatLikePattern("%", methodCall.Arguments[0], null, state)),
            "ToLower" or "ToLowerInvariant" => new FunctionCallNode("lower", [instance]),
            "ToUpper" or "ToUpperInvariant" => new FunctionCallNode("upper", [instance]),
            "Trim" => new FunctionCallNode("trimBoth", [instance]),
            "TrimStart" => new FunctionCallNode("trimLeft", [instance]),
            "TrimEnd" => new FunctionCallNode("trimRight", [instance]),
            "Replace" => new FunctionCallNode("replaceAll", [
                instance,
                TranslateExpression(methodCall.Arguments[0], state),
                TranslateExpression(methodCall.Arguments[1], state)
            ]),
            "Substring" => methodCall.Arguments.Count == 2
                ? new FunctionCallNode("substring", [
                    instance,
                    new BinaryOpNode(
                        TranslateExpression(methodCall.Arguments[0], state),
                        "+",
                        new LiteralNode(1, LiteralType.Integer)), // CH is 1-based
                    TranslateExpression(methodCall.Arguments[1], state)
                ])
                : new FunctionCallNode("substring", [
                    instance,
                    new BinaryOpNode(
                        TranslateExpression(methodCall.Arguments[0], state),
                        "+",
                        new LiteralNode(1, LiteralType.Integer))
                ]),
            _ => throw new NotSupportedException($"String method not supported: {methodCall.Method.Name}")
        };
    }

    private ExpressionNode ConcatLikePattern(string? prefix, LinqExpression argExpr, string? suffix, QueryState state)
    {
        // If the argument is a constant string, we can build a simple literal pattern
        var value = EvaluateExpression(argExpr);
        if (value is string s)
        {
            var pattern = $"{prefix}{s}{suffix}";
            return new LiteralNode(pattern, LiteralType.String);
        }

        // Dynamic — use concat()
        var parts = new List<ExpressionNode>();
        if (prefix is not null) parts.Add(new LiteralNode(prefix, LiteralType.String));
        parts.Add(TranslateExpression(argExpr, state));
        if (suffix is not null) parts.Add(new LiteralNode(suffix, LiteralType.String));
        return new FunctionCallNode("concat", parts);
    }

    private ExpressionNode TranslateMathMethod(MethodCallExpression methodCall, QueryState state)
    {
        var functionName = methodCall.Method.Name switch
        {
            "Abs" => "abs",
            "Round" => "round",
            "Ceiling" or "Ceil" => "ceil",
            "Floor" => "floor",
            "Log" => "log",
            "Log2" => "log2",
            "Log10" => "log10",
            "Sqrt" => "sqrt",
            "Pow" or "Power" => "pow",
            "Exp" => "exp",
            "Max" => "greatest",
            "Min" => "least",
            _ => throw new NotSupportedException($"Math method not supported: {methodCall.Method.Name}")
        };

        var args = methodCall.Arguments.Select(a => TranslateExpression(a, state)).ToArray();
        return new FunctionCallNode(functionName, args);
    }

    private ExpressionNode TranslateContains(MethodCallExpression methodCall, QueryState state)
    {
        // Two forms:
        // 1. Enumerable.Contains(collection, item) — static extension
        // 2. list.Contains(item) — instance method

        LinqExpression collectionExpr;
        LinqExpression itemExpr;

        if (methodCall.Object is not null)
        {
            // Instance: list.Contains(item)
            collectionExpr = methodCall.Object;
            itemExpr = methodCall.Arguments[0];
        }
        else
        {
            // Static: Enumerable.Contains(collection, item)
            collectionExpr = methodCall.Arguments[0];
            itemExpr = methodCall.Arguments[1];
        }

        var item = TranslateExpression(itemExpr, state);

        // Handle ReadOnlySpan-based Contains (.NET 8+ optimization)
        // The compiler may convert array.Contains() to use ReadOnlySpan which can't be evaluated
        if (collectionExpr is MethodCallExpression spanCall && collectionExpr.Type.IsGenericType
            && collectionExpr.Type.GetGenericTypeDefinition().FullName == "System.ReadOnlySpan`1")
        {
            // The span is typically created from an implicit conversion — find the source array
            var sourceArray = spanCall.Arguments.Count > 0 ? spanCall.Arguments[0] : spanCall.Object;
            if (sourceArray is not null)
            {
                var arrayValue = EvaluateExpression(sourceArray);
                if (arrayValue is IEnumerable enumerable2 and not string)
                {
                    var values2 = enumerable2.Cast<object>().Select(TranslateConstantValue).ToArray();
                    return new InNode(item, new InListSource(values2));
                }
            }
        }

        var collectionValue = EvaluateExpression(collectionExpr);

        if (collectionValue is IEnumerable enumerable and not string)
        {
            var values = enumerable.Cast<object>()
                .Select(TranslateConstantValue).ToArray();
            return new InNode(item, new InListSource(values));
        }

        throw new NotSupportedException("Contains is only supported with in-memory collections.");
    }

    private ExpressionNode TranslateDateTimeMethod(MethodCallExpression methodCall, QueryState state)
    {
        var instance = TranslateExpression(methodCall.Object!, state);

        return methodCall.Method.Name switch
        {
            "AddDays" => new FunctionCallNode("addDays", [instance, TranslateExpression(methodCall.Arguments[0], state)]),
            "AddHours" => new FunctionCallNode("addHours", [instance, TranslateExpression(methodCall.Arguments[0], state)]),
            "AddMinutes" => new FunctionCallNode("addMinutes", [instance, TranslateExpression(methodCall.Arguments[0], state)]),
            "AddSeconds" => new FunctionCallNode("addSeconds", [instance, TranslateExpression(methodCall.Arguments[0], state)]),
            "AddMonths" => new FunctionCallNode("addMonths", [instance, TranslateExpression(methodCall.Arguments[0], state)]),
            "AddYears" => new FunctionCallNode("addYears", [instance, TranslateExpression(methodCall.Arguments[0], state)]),
            _ => throw new NotSupportedException($"DateTime method not supported: {methodCall.Method.Name}")
        };
    }

    private static bool IsAggregateMethod(MethodCallExpression methodCall)
    {
        return methodCall.Method.Name is "Count" or "LongCount" or "Sum" or "Average"
            or "Min" or "Max" or "First" or "FirstOrDefault";
    }

    private ExpressionNode TranslateAggregate(MethodCallExpression methodCall, QueryState state)
    {
        return methodCall.Method.Name switch
        {
            "Count" or "LongCount" => methodCall.Arguments.Count > 1
                ? new FunctionCallNode("countIf", [TranslateExpression(ExtractLambda(methodCall.Arguments[1]).Body, state)])
                : new FunctionCallNode("count", []),
            "Sum" => TranslateAggregateWithSelector("sum", methodCall, state),
            "Average" => TranslateAggregateWithSelector("avg", methodCall, state),
            "Min" => TranslateAggregateWithSelector("min", methodCall, state),
            "Max" => TranslateAggregateWithSelector("max", methodCall, state),
            "First" or "FirstOrDefault" => new StarNode(), // In GroupBy context, just pass through
            _ => throw new NotSupportedException($"Aggregate method not supported: {methodCall.Method.Name}")
        };
    }

    private ExpressionNode TranslateAggregateWithSelector(string functionName, MethodCallExpression methodCall, QueryState state)
    {
        if (methodCall.Arguments.Count > 1)
        {
            var selector = ExtractLambda(methodCall.Arguments[1]);
            var arg = TranslateExpression(selector.Body, state);
            return new FunctionCallNode(functionName, [arg]);
        }

        // No selector — applied to the element itself
        return new FunctionCallNode(functionName, [new StarNode()]);
    }

    private ExpressionNode TranslateUnary(UnaryExpression unary, QueryState state)
    {
        return unary.NodeType switch
        {
            ExpressionType.Not => new UnaryOpNode("NOT", TranslateExpression(unary.Operand, state)),
            ExpressionType.Negate or ExpressionType.NegateChecked
                => new UnaryOpNode("-", TranslateExpression(unary.Operand, state)),
            ExpressionType.Convert or ExpressionType.ConvertChecked
                => TranslateExpression(unary.Operand, state), // Strip conversion
            ExpressionType.Quote => TranslateExpression(unary.Operand, state),
            _ => throw new NotSupportedException($"Unary operator not supported: {unary.NodeType}")
        };
    }

    private ExpressionNode TranslateNewToTuple(NewExpression newExpr, QueryState state)
    {
        // Anonymous types in expressions (not in Select) become tuples
        var elements = newExpr.Arguments.Select(a => TranslateExpression(a, state)).ToArray();
        return elements.Length == 1 ? elements[0] : new TupleNode(elements);
    }

    private ExpressionNode TranslateConditional(ConditionalExpression conditional, QueryState state)
    {
        return new FunctionCallNode("if", [
            TranslateExpression(conditional.Test, state),
            TranslateExpression(conditional.IfTrue, state),
            TranslateExpression(conditional.IfFalse, state)
        ]);
    }

    // ── Helpers ──

    private static ExpressionNode TranslateConstantValue(object? value)
    {
        return value switch
        {
            null => new LiteralNode(null, LiteralType.Null),
            bool b => new LiteralNode(b, LiteralType.Boolean),
            int i => new LiteralNode(i, LiteralType.Integer),
            long l => new LiteralNode(l, LiteralType.Integer),
            short s => new LiteralNode((int)s, LiteralType.Integer),
            byte b => new LiteralNode((int)b, LiteralType.Integer),
            float f => new LiteralNode((double)f, LiteralType.Float),
            double d => new LiteralNode(d, LiteralType.Float),
            decimal d => new LiteralNode((double)d, LiteralType.Float),
            string s => new LiteralNode(s, LiteralType.String),
            DateTime dt => new LiteralNode(dt.ToString("yyyy-MM-dd HH:mm:ss"), LiteralType.String),
            Enum e => new LiteralNode(Convert.ToInt32(e), LiteralType.Integer),
            _ => throw new NotSupportedException($"Constant type not supported: {value.GetType()}")
        };
    }

    private static LambdaExpression ExtractLambda(LinqExpression expr)
    {
        if (expr is UnaryExpression { NodeType: ExpressionType.Quote } unary)
            return (LambdaExpression)unary.Operand;
        return (LambdaExpression)expr;
    }

    private static T EvaluateConstant<T>(LinqExpression expr)
    {
        if (expr is ConstantExpression constant)
            return (T)constant.Value!;
        return (T)EvaluateExpression(expr)!;
    }

    private static object? EvaluateExpression(LinqExpression expr)
    {
        if (expr is ConstantExpression constant)
            return constant.Value;

        if (expr is MemberExpression member)
        {
            var obj = member.Expression is not null ? EvaluateExpression(member.Expression) : null;
            return member.Member switch
            {
                FieldInfo fi => fi.GetValue(obj),
                PropertyInfo pi => pi.GetValue(obj),
                _ => LinqExpression.Lambda(expr).Compile().DynamicInvoke()
            };
        }

        if (expr is NewArrayExpression newArray)
        {
            var elements = newArray.Expressions.Select(e => EvaluateExpression(e)).ToArray();
            var array = Array.CreateInstance(newArray.Type.GetElementType()!, elements.Length);
            for (var i = 0; i < elements.Length; i++)
                array.SetValue(elements[i], i);
            return array;
        }

        // Use Func<object> to avoid DynamicInvoke issues with top-level statements and closures
        var converted = LinqExpression.Convert(expr, typeof(object));
        return LinqExpression.Lambda<Func<object>>(converted).Compile()();
    }

    private static bool IsNullConstant(LinqExpression expr)
    {
        return expr is ConstantExpression { Value: null };
    }

    private static bool IsGroupingType(Type type)
    {
        if (!type.IsGenericType) return false;
        var def = type.GetGenericTypeDefinition();
        return def == typeof(IGrouping<,>);
    }
}

internal class QueryState
{
    public Type? ElementType { get; set; }
    public FromClauseNode? From { get; set; }
    public List<SelectExpressionNode> Columns { get; } = [];
    public List<JoinClauseNode> Joins { get; } = [];
    public ExpressionNode? Where { get; set; }
    public ExpressionNode? Prewhere { get; set; }
    public List<ExpressionNode> GroupBy { get; } = [];
    public GroupByModifier GroupByModifier { get; set; }
    public ExpressionNode? Having { get; set; }
    public List<OrderByItemNode> OrderBy { get; } = [];
    public LimitClauseNode? Limit { get; set; }
    public LimitByClauseNode? LimitBy { get; set; }
    public ArrayJoinClauseNode? ArrayJoin { get; set; }
    public List<SettingNode> Settings { get; } = [];
    public List<CteNode> Ctes { get; } = [];
    public bool Distinct { get; set; }
    public List<ExpressionNode>? DistinctOn { get; set; }

    public SelectQueryNode Build()
    {
        return new SelectQueryNode(
            Columns.Count > 0 ? Columns : [new SelectExpressionNode(new StarNode())],
            From,
            Joins.Count > 0 ? Joins : null,
            Prewhere,
            Where,
            GroupBy.Count > 0 ? GroupBy : null,
            GroupByModifier,
            Having,
            OrderBy.Count > 0 ? OrderBy : null,
            Limit,
            LimitBy,
            ArrayJoin,
            Settings.Count > 0 ? Settings : null,
            Ctes.Count > 0 ? Ctes : null,
            Distinct,
            DistinctOn);
    }
}
