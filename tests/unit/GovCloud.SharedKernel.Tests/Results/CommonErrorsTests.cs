using GovCloud.SharedKernel.Results;

namespace GovCloud.SharedKernel.Tests.Results;

public sealed class CommonErrorsTests
{
    [Fact]
    public void RequiredField_uses_stable_code_and_persian_sentence()
    {
        var error = CommonErrors.RequiredField("عنوان");

        Assert.Equal(CommonErrors.RequiredFieldCode, error.Code);
        Assert.Equal("فیلد «عنوان» الزامی است.", error.Message);
    }

    [Fact]
    public void InvalidDigit_message_is_persian_only_for_users()
    {
        var error = CommonErrors.InvalidDigit();

        Assert.Equal(CommonErrors.InvalidDigitCode, error.Code);
        Assert.Equal("رقم واردشده معتبر نیست.", error.Message);
        Assert.DoesNotContain("common.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvertedDateRange_message_is_persian_only_for_users()
    {
        var error = CommonErrors.InvertedDateRange();

        Assert.Equal(CommonErrors.InvertedDateRangeCode, error.Code);
        Assert.Equal("بازه تاریخ نامعتبر است؛ تاریخ پایان باید بعد از تاریخ شروع باشد.", error.Message);
        Assert.DoesNotContain(error.Code, error.Message, StringComparison.Ordinal);
    }
}
