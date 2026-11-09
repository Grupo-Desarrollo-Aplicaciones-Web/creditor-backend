using System.Globalization;
using Creditor.Domain.AccountsPayable;
using Creditor.Domain.Common;

namespace Creditor.DomainTests;

/// <summary>Exercises the domain directly, without HTTP, EF or a database.</summary>
public sealed class DomainInvariantTests
{
    private static readonly DateOnly Today = new(2026, 11, 2);
    private static readonly DateOnly PurchasedOn = new(2026, 10, 1);
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    [InlineData("0.001")]
    [InlineData("10000000")]
    public void MoneyRejectsAmountsOutsideR02(string value)
    {
        var error = Assert.Throws<DomainValidationException>(() => new Money(decimal.Parse(value, CultureInfo.InvariantCulture), "PEN"));
        Assert.Contains("amount", error.Errors.Keys);
    }

    [Fact]
    public void MoneyNormalizesCurrencyAndHasValueEquality()
    {
        Assert.Equal(new Money(0.01m, "PEN"), new Money(0.01m, " pen "));
        Assert.Equal(9_999_999.99m, new Money(9_999_999.99m, "USD").Amount);
        Assert.NotEqual(new Money(1m, "PEN"), new Money(1m, "USD"));
        Assert.Throws<DomainValidationException>(() => new Money(1m, "EUR"));
    }

    [Theory]
    [InlineData("1999-12-31", "2026-11-02", "purchasedOn")]
    [InlineData("2026-11-03", "2026-11-04", "purchasedOn")]
    [InlineData("2026-10-01", "2026-09-30", "dueOn")]
    [InlineData("2026-10-01", "2101-01-01", "dueOn")]
    public void PurchaseEnforcesReportDateBounds(string purchasedOn, string dueOn, string field)
    {
        var error = Assert.Throws<DomainValidationException>(() => new Purchase(Guid.NewGuid(), Guid.NewGuid(),
            "F001-001", "Inventory", "PEN", 100m, DateOnly.Parse(purchasedOn), DateOnly.Parse(dueOn), Now, Today));
        Assert.Contains(field, error.Errors.Keys);
    }

    [Fact]
    public void PurchaseNormalizesReferenceAndAcceptsBoundaryDates()
    {
        var purchase = new Purchase(Guid.NewGuid(), Guid.NewGuid(), " f001-001 ", " Inventory ", " usd ",
            0.01m, new(2000, 1, 1), new(2100, 12, 31), Now, Today);
        Assert.Equal("f001-001", purchase.Reference);
        Assert.Equal("F001-001", purchase.NormalizedReference);
        Assert.Equal("USD", purchase.Currency);
        Assert.Equal("Inventory", purchase.Description);
    }

    [Fact]
    public void PaymentInheritsIdentityAndCurrencyAndCannotBypassTheAggregate()
    {
        var purchase = NewPurchase();
        var version = purchase.Version;
        var payment = purchase.RecordPayment(30m, Today, " transfer ", null, Now, Today);
        Assert.Equal(purchase.Id, payment.PurchaseId);
        Assert.Equal(purchase.BusinessId, payment.BusinessId);
        Assert.Equal(purchase.Currency, payment.Currency);
        Assert.Equal("transfer", payment.Note);
        Assert.Equal(70m, purchase.Balance);
        Assert.Equal(30m, purchase.PaidAmount);
        Assert.NotEqual(version, purchase.Version);
        Assert.Throws<NotSupportedException>(() => ((ICollection<Payment>)purchase.Payments).Clear());
        Assert.Empty(typeof(Payment).GetConstructors());
    }

    [Theory]
    [InlineData("0", "2026-11-02", "PEN", "amount")]
    [InlineData("100.01", "2026-11-02", "PEN", "amount")]
    [InlineData("1.001", "2026-11-02", "PEN", "amount")]
    [InlineData("1", "2026-09-30", "PEN", "paidOn")]
    [InlineData("1", "2026-11-03", "PEN", "paidOn")]
    [InlineData("1", "2026-11-02", "USD", "currency")]
    public void RejectedPaymentDoesNotMutateHistoryOrVersion(string amount, string paidOn, string currency, string field)
    {
        var purchase = NewPurchase();
        var version = purchase.Version;
        var error = Assert.Throws<DomainValidationException>(() => purchase.RecordPayment(
            decimal.Parse(amount, CultureInfo.InvariantCulture), DateOnly.Parse(paidOn), null, currency, Now, Today));
        Assert.Contains(field, error.Errors.Keys);
        Assert.Equal(version, purchase.Version);
        Assert.Empty(purchase.Payments);
        Assert.Equal(100m, purchase.Balance);
    }

    [Fact]
    public void LongPaymentNoteIsRejectedBeforeMutation()
    {
        var purchase = NewPurchase();
        Assert.Throws<DomainValidationException>(() => purchase.RecordPayment(1m, Today, new string('a', 201), null, Now, Today));
        Assert.Empty(purchase.Payments);
    }

    [Fact]
    public void FullyPaidPurchaseHasNoFurtherPaymentCapacity()
    {
        var purchase = NewPurchase();
        purchase.RecordPayment(33.33m, Today, null, null, Now, Today);
        purchase.RecordPayment(66.67m, Today, null, null, Now, Today);
        Assert.Equal(0m, purchase.Balance);
        Assert.Equal("settled", purchase.StatusOn(Today));
        Assert.Throws<DomainValidationException>(() => purchase.RecordPayment(0.01m, Today, null, null, Now, Today));
        Assert.Equal(2, purchase.Payments.Count);
    }

    private static Purchase NewPurchase() => new(Guid.NewGuid(), Guid.NewGuid(), "F001-001", "Inventory",
        "PEN", 100m, PurchasedOn, Today.AddDays(-1), Now, Today);
}
