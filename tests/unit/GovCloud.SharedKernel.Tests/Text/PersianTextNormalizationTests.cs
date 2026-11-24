using GovCloud.SharedKernel.Text;

namespace GovCloud.SharedKernel.Tests.Text;

public sealed class PersianTextNormalizationTests
{
    [Theory]
    [InlineData("ي", "ی")]
    [InlineData("علي", "علی")]
    [InlineData("كتـاب", "کتاب")]
    [InlineData("ك", "ک")]
    public void Normalize_maps_arabic_yeh_and_kaf_and_strips_tatweel(string input, string expected)
    {
        Assert.Equal(expected, PersianTextNormalization.Normalize(input));
    }

    [Theory]
    [InlineData("۰۱۲۳۴۵۶۷۸۹", "0123456789")]
    [InlineData("٠١٢٣٤٥٦٧٨٩", "0123456789")]
    [InlineData("سال ۱۴۰۳", "سال 1403")]
    public void Normalize_maps_persian_and_arabic_digits_to_latin(string input, string expected)
    {
        Assert.Equal(expected, PersianTextNormalization.Normalize(input));
    }

    [Theory]
    [InlineData("۰۱۲", "012")]
    [InlineData("٠١٢", "012")]
    [InlineData("12۳", "123")]
    public void NormalizeDigits_only_maps_digits(string input, string expected)
    {
        Assert.Equal(expected, PersianTextNormalization.NormalizeDigits(input));
    }

    [Fact]
    public void NormalizeDigits_does_not_apply_letter_or_tatweel_rules()
    {
        Assert.Equal("يـك", PersianTextNormalization.NormalizeDigits("يـك"));
    }

    [Theory]
    [InlineData("نیم\u200Cفاصله", "نیم\u200Cفاصله")]
    [InlineData("نیم\u200C\u200Cفاصله", "نیم\u200Cفاصله")]
    [InlineData("\u200Cشروع", "شروع")]
    [InlineData("پایان\u200C", "پایان")]
    public void Normalize_collapses_and_trims_zwnj(string input, string expected)
    {
        Assert.Equal(expected, PersianTextNormalization.Normalize(input));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    public void Normalize_null_or_empty_returns_empty(string? input, string expected)
    {
        Assert.Equal(expected, PersianTextNormalization.Normalize(input));
        Assert.Equal(expected, PersianTextNormalization.NormalizeDigits(input));
    }

    [Fact]
    public void Normalize_is_idempotent()
    {
        const string raw = "علي\u200C\u200Cرضا ـ كتاب ۱۴۰۳";

        var once = PersianTextNormalization.Normalize(raw);
        var twice = PersianTextNormalization.Normalize(once);

        Assert.Equal("علی\u200Cرضا  کتاب 1403", once);
        Assert.Equal(once, twice);
    }
}
