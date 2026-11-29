namespace GovCloud.Modules.Audit.Infrastructure.Siem;

public static class SiemExportBackoff
{
    public static TimeSpan ForAttempt(int attemptCount)
    {
        if (attemptCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(attemptCount));
        }

        var seconds = attemptCount switch
        {
            1 => 2,
            2 => 4,
            3 => 8,
            4 => 16,
            5 => 32,
            6 => 64,
            7 => 128,
            _ => 300,
        };
        return TimeSpan.FromSeconds(seconds);
    }
}
