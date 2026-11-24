using GovCloud.SharedKernel.Results;

namespace GovCloud.SharedKernel.Tests.Results;

public sealed class ResultTests
{
    [Fact]
    public void Success_has_no_error_and_exposes_value()
    {
        var result = Result.Success(42);

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(42, result.Value);
        Assert.Throws<InvalidOperationException>(() => _ = result.Error);
    }

    [Fact]
    public void Failure_exposes_stable_code_and_persian_message()
    {
        var error = CommonErrors.RequiredField("نام");
        var result = Result.Failure<int>(error);

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.RequiredFieldCode, result.Error.Code);
        Assert.Equal("فیلد «نام» الزامی است.", result.Error.Message);
        Assert.Throws<InvalidOperationException>(() => _ = result.Value);
    }

    [Fact]
    public void Non_generic_failure_round_trips_error()
    {
        var error = CommonErrors.InvalidDigit();
        var result = Result.Failure(error);

        Assert.True(result.IsFailure);
        Assert.Equal(error, result.Error);
        Assert.Throws<InvalidOperationException>(() => _ = Result.Success().Error);
    }
}
