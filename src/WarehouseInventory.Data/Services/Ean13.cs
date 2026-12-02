namespace WarehouseInventory.Data.Services;

public static class Ean13
{
    public static string WithCheckDigit(string twelveDigits)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            var digit = twelveDigits[i] - '0';
            sum += i % 2 == 0 ? digit : digit * 3;
        }

        return twelveDigits + (10 - sum % 10) % 10;
    }

    public static bool IsValid(string code)
    {
        if (code.Length != 13 || !code.All(char.IsDigit))
        {
            return false;
        }

        return WithCheckDigit(code[..12]) == code;
    }
}
