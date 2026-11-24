using GovCloud.SharedKernel.Messaging;

namespace GovCloud.SharedKernel.Tests.Messaging;

public sealed class DuplicateGuardTests
{
    [Fact]
    public void TryAccept_allows_first_delivery_only()
    {
        var guard = new DuplicateGuard();
        var id = Guid.CreateVersion7();

        Assert.True(guard.TryAccept(id));
        Assert.False(guard.TryAccept(id));
    }
}
