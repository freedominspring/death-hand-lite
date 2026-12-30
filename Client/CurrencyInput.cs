using System.Text.RegularExpressions;

namespace DeadSignalNative
{
    internal static class CurrencyInput
    {
        internal static bool ValidGold(string value, int decimals)
        {
            return value != null && value.Length <= 40 &&
                Regex.IsMatch(value.Trim(), "^[0-9]{1,16}(\\.[0-9]{1," + decimals + "})?$", RegexOptions.CultureInvariant);
        }
    }
}
