using System.Globalization;
using System.Text.RegularExpressions;

namespace Nanika.Services
{
    internal enum CurrencyRequestError { None, Format, Amount }

    internal sealed record CurrencyRequest(decimal Amount, string Code, string Name)
    {
        public string Key => "currency:" + Code + ":" + Amount.ToString("G29", CultureInfo.InvariantCulture);
    }

    internal static class CurrencyRequestParser
    {
        private static readonly Regex Pattern = new(
            @"^(?<amount>(?:[0-9]{1,3}(?:,[0-9]{3})+|[0-9]+)(?:\.[0-9]+)?)\s*(?<currency>USD|달러|JPY|엔화|엔|EUR|유로)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, System.TimeSpan.FromMilliseconds(100));

        public static CurrencyRequestError Parse(string input, out CurrencyRequest? request)
        {
            request = null;
            if (input.Length > 256) return CurrencyRequestError.Format;
            Match match = Pattern.Match(input.Trim());
            if (!match.Success) return CurrencyRequestError.Format;
            if (!decimal.TryParse(match.Groups["amount"].Value,
                NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out decimal amount) || amount <= 0)
                return CurrencyRequestError.Amount;
            string unit = match.Groups["currency"].Value.ToUpperInvariant();
            var (code, name) = unit switch
            {
                "USD" or "달러" => ("USD", "미국 달러"),
                "JPY" or "엔" or "엔화" => ("JPY", "일본 엔"),
                _ => ("EUR", "유로")
            };
            request = new CurrencyRequest(amount, code, name);
            return CurrencyRequestError.None;
        }
    }
}
