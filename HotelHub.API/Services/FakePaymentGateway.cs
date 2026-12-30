using HotelHub.API.DTOs;

namespace HotelHub.API.Services;

// A FAKE payment gateway for learning. Real projects use Stripe / PayPal etc.
// Test cards:  4242 4242 4242 4242 -> success
//              4000 0000 0000 0002 -> declined
public class FakePaymentGateway
{
    public string? ValidateCard(PayRequest card)
    {
        if (string.IsNullOrWhiteSpace(card.CardHolder))
            return "Card holder name is required.";

        string number = Digits(card.CardNumber);
        if (number.Length != 16 || !PassesLuhn(number))
            return "Card number is not valid.";

        if (!TryParseExpiry(card.Expiry, out var lastDay) || lastDay < DateTime.Today)
            return "Card expiry is not valid (use MM/YY).";

        int cvvLength = Digits(card.Cvv).Length;
        if (cvvLength < 3 || cvvLength > 4)
            return "CVV must be 3 or 4 digits.";

        return null;
    }

    public (bool Success, string? Reference, string? Error) Charge(PayRequest card)
    {
        if (Digits(card.CardNumber) == "4000000000000002")
            return (false, null, "Your card was declined.");

        string reference = "TXN-" + Guid.NewGuid().ToString("N")[..12].ToUpper();
        return (true, reference, null);
    }

    private static string Digits(string? text) =>
        new string((text ?? "").Where(char.IsDigit).ToArray());

    // Luhn algorithm: the standard check every card number must pass.
    private static bool PassesLuhn(string number)
    {
        int sum = 0;
        bool doubleIt = false;
        for (int i = number.Length - 1; i >= 0; i--)
        {
            int d = number[i] - '0';
            if (doubleIt)
            {
                d *= 2;
                if (d > 9) d -= 9;
            }
            sum += d;
            doubleIt = !doubleIt;
        }
        return sum % 10 == 0;
    }

    private static bool TryParseExpiry(string? text, out DateTime lastDayOfMonth)
    {
        lastDayOfMonth = default;
        var parts = (text ?? "").Split('/');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int month) || !int.TryParse(parts[1], out int year))
            return false;
        if (month < 1 || month > 12) return false;
        if (year < 100) year += 2000;
        lastDayOfMonth = new DateTime(year, month, 1).AddMonths(1).AddDays(-1);
        return true;
    }
}