using System.Text;

namespace ClickHouseSharp.Types;

public static class NamingConventions
{
    public static string PascalCase(string snakeName)
    {
        var sb = new StringBuilder();
        var capitalizeNext = true;
        foreach (var c in snakeName)
        {
            if (c == '_')
            {
                capitalizeNext = true;
                continue;
            }
            sb.Append(capitalizeNext ? char.ToUpperInvariant(c) : c);
            capitalizeNext = false;
        }
        return sb.ToString();
    }
}
