using NLog;
using NLog.Targets;

namespace MongoLab.Desktop.Logging;

[Target("Ui")]
public sealed class UiLogTarget : TargetWithLayout
{
    public static event Action<string>? MessageWritten;

    protected override void Write(LogEventInfo logEvent)
    {
        var text = Layout?.Render(logEvent) ?? logEvent.FormattedMessage;
        MessageWritten?.Invoke(text);
    }
}