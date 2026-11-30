namespace Core.Helpers;

public static class FormatHelper
{
    private const string CountryCode = "998";
    private const int LocalPhoneLength = 9;

    /// <summary>
    /// Telefonni bazada saqlanadigan ko'rinishga keltiradi: faqat raqamlar, mamlakat kodisiz.
    /// 998 faqat to'liq xalqaro raqamning boshidan olib tashlanadi — mahalliy qism ham
    /// 998 bilan boshlanishi yoki uni o'z ichida saqlashi mumkin (masalan +998 99 8XX XX XX).
    /// </summary>
    public static string MakeValidPhone(string raw)
    {
        var digits = new string(raw.Where(char.IsAsciiDigit).ToArray());

        return digits.Length == CountryCode.Length + LocalPhoneLength && digits.StartsWith(CountryCode)
            ? digits[CountryCode.Length..]
            : digits;
    }

    /// <summary>
    /// Eski xato format: barcha "998" o'chirilgani uchun qisqarib saqlangan raqam. Shunday
    /// yozilgan userlarni topish uchun kerak. Raqam bu xatoga tushmaydigan bo'lsa — <c>null</c>.
    /// </summary>
    public static string? MakeLegacyPhone(string raw)
    {
        var local = MakeValidPhone(raw);

        if (local.Length != LocalPhoneLength || !local.Contains(CountryCode))
            return null;

        return (CountryCode + local).Replace(CountryCode, "");
    }
}
