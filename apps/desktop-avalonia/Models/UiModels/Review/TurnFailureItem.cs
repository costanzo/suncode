using System.Text.Json;
using SunCode.Desktop.Infrastructure;

namespace SunCode.Desktop.Models;

public sealed record TurnFailureItem(
    string TurnId,
    string Code,
    string Message,
    string ExchangeId = "",
    string Provider = "",
    string ModelId = "",
    string ToolCallId = "",
    string ToolName = "")
{
    public bool HasProviderCall => ExchangeId.Length > 0;
    public bool HasToolCall => ToolCallId.Length > 0;
    public bool IsDenied => !HasProviderCall && Code == "authorization_denied";
    public bool IsNetworkFailure => !HasToolCall && (Code == "network_unavailable"
        || (Code == "transient" && Message.Contains("request transport failed", StringComparison.OrdinalIgnoreCase)));
    public bool HasProviderModel => Provider.Length > 0 || ModelId.Length > 0;
    public string ProviderModel => string.Join(" · ", new[] { Provider, ModelId }.Where(value => value.Length > 0));
    public string Title => this switch
    {
        { HasProviderCall: true } => LocalizationService.GetString("LocProviderRequestFailed", "Provider request failed"),
        { IsDenied: true } => LocalizationService.GetString("LocReviewDenied", "Approval denied"),
        { HasToolCall: true } => LocalizationService.GetString("LocReviewToolFailed", "Tool execution failed"),
        { IsNetworkFailure: true } => LocalizationService.GetString("LocNetworkUnavailable", "Network unavailable"),
        _ => LocalizationService.GetString("LocTurnFailed", "Turn failed")
    };
    public string Summary => this switch
    {
        { IsDenied: true, ToolName: "bash" } => LocalizationService.GetString("LocReviewDeniedCommand", "The command did not run. This turn has stopped."),
        { IsDenied: true } => LocalizationService.GetString("LocReviewDeniedOperation", "The operation did not run. This turn has stopped."),
        { HasToolCall: true } => $"{ToolStates.Summary(ToolName)} · {ToolStates.ErrorText(Code)}",
        { HasProviderCall: false, IsNetworkFailure: true } => LocalizationService.GetString("LocReviewNetworkHint", "Check your internet connection, then send your message again when you’re back online."),
        _ when !string.IsNullOrWhiteSpace(Message) => Message,
        _ when !string.IsNullOrWhiteSpace(Code) => Code,
        _ => LocalizationService.GetString("LocFailureReasonUnavailable", "The failure reason is unavailable.")
    };
    public string ToolAction => IsDenied
        ? LocalizationService.GetString("LocReviewViewDeniedTool", "View denied tool")
        : LocalizationService.GetString("LocReviewViewFailedTool", "View failed tool");

    internal static TurnFailureItem FromCall(ProviderTraceItem call)
    {
        var code = string.Empty;
        var message = call.ErrorText;
        try
        {
            using var error = JsonDocument.Parse(call.ErrorText);
            if (error.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (error.RootElement.TryGetProperty("code", out var value) && value.ValueKind == JsonValueKind.String)
                    code = value.GetString() ?? string.Empty;
                if (error.RootElement.TryGetProperty("message", out value) && value.ValueKind == JsonValueKind.String)
                    message = value.GetString() ?? string.Empty;
            }
        }
        catch (JsonException) { }
        return new(call.TurnId, code, message, call.ExchangeId, call.Provider, call.ModelId);
    }
}
