using System.Collections.ObjectModel;
using SunCode.Desktop.Infrastructure;
using SunCode.Desktop.Models;

namespace SunCode.Desktop.ViewModels;

// Turn-grouped tool calls for the selected session and the inspector
// selection. The conversation owns event decoding and the compact active-tool
// row; drawer visibility stays with the window layout.
public sealed class ToolActivityViewModel : ObservableObject
{
    private ToolActivityTurnItem? _selectedTurn;
    private ToolActivityItem? _selectedTool;
    private bool _followActiveTool = true;

    public ObservableCollection<ToolActivityTurnItem> Turns { get; } = [];
    internal event Action? DetailFocusRequested;

    internal void RequestDetailFocus() => DetailFocusRequested?.Invoke();

    public ToolActivityTurnItem? SelectedTurn
    {
        get => _selectedTurn;
        private set
        {
            if (SetProperty(ref _selectedTurn, value))
                OnPropertyChanged(nameof(SelectedTitle));
        }
    }

    public ToolActivityItem? SelectedTool
    {
        get => _selectedTool;
        private set
        {
            if (SetProperty(ref _selectedTool, value))
            {
                OnPropertyChanged(nameof(HasSelectedTool));
                OnPropertyChanged(nameof(SelectedTitle));
            }
        }
    }

    public bool HasTurns => Turns.Count > 0;
    public bool HasSelectedTool => SelectedTool is not null;
    public string Summary
    {
        get
        {
            var turns = Turns.Count == 1
                ? LocalizationService.GetString("LocToolTurnCountOne", "1 turn")
                : string.Format(LocalizationService.GetString("LocToolTurnCount", "{0} turns"), Turns.Count);
            if (Turns.Count == 0) return turns;
            var count = Turns.Sum(turn => turn.Tools.Count);
            var calls = count == 1
                ? LocalizationService.GetString("LocToolCallCountOne", "1 call")
                : string.Format(LocalizationService.GetString("LocToolCallCount", "{0} calls"), count);
            return $"{turns} · {calls}";
        }
    }

    public string SelectedTitle => SelectedTool is null || SelectedTurn is null
        ? LocalizationService.GetString("LocSelectToolCall", "Select a tool call")
        : string.Format(LocalizationService.GetString("LocToolCallPosition", "{0} · Call {1} of {2}"),
            SelectedTurn.Title, SelectedTurn.Tools.IndexOf(SelectedTool) + 1, SelectedTurn.Tools.Count);

    internal string? SelectedDetails()
    {
        if (SelectedTool is not { } tool) return null;
        var lines = new List<string>
        {
            SelectedTitle,
            tool.Name == tool.DisplayName ? tool.DisplayName : $"{tool.DisplayName} ({tool.Name})",
            $"{LocalizationService.GetString("LocStatus", "Status")}: {tool.StateText}",
            $"{LocalizationService.GetString("LocToolCallId", "Tool call")}: {tool.ToolCallId}"
        };
        if (tool.HasRequest) lines.AddRange(["", LocalizationService.GetString("LocRequest", "Request"), tool.Request]);
        if (tool.HasOutput) lines.AddRange(["", LocalizationService.GetString("LocLiveOutput", "Live output"), tool.Output]);
        if (tool.HasResult) lines.AddRange(["", LocalizationService.GetString("LocResult", "Result"), tool.Result]);
        if (tool.HasError) lines.AddRange(["", LocalizationService.GetString("LocError", "Error"), tool.ErrorText]);
        return string.Join(Environment.NewLine, lines);
    }

    // The most recent turn that is still running and has a running tool.
    internal (ToolActivityTurnItem Turn, ToolActivityItem Tool)? ActiveTool
    {
        get
        {
            var turn = Turns.LastOrDefault(item => item.IsActive);
            var tool = turn?.Tools.LastOrDefault(item => item.IsActive);
            return turn is null || tool is null ? null : (turn, tool);
        }
    }

    public void Select(ToolActivityTurnItem turn, ToolActivityItem tool)
    {
        _followActiveTool = false;
        SetSelection(turn, tool);
    }

    private void SetSelection(ToolActivityTurnItem turn, ToolActivityItem tool)
    {
        turn.IsExpanded = true;
        SelectedTurn = turn;
        SelectedTool = tool;
    }

    public void Select(ToolActivityItem tool)
    {
        if (Turns.FirstOrDefault(item => item.TurnId == tool.TurnId) is { } turn) Select(turn, tool);
    }

    public void ToggleTurn(ToolActivityTurnItem turn)
    {
        _followActiveTool = false;
        turn.IsExpanded = !turn.IsExpanded;
        SelectedTurn = turn;
        if (SelectedTool is null || SelectedTool.TurnId != turn.TurnId)
            SelectedTool = turn.Tools.FirstOrDefault();
    }

    internal bool TrySelect(string turnId, string toolCallId)
    {
        var turn = Turns.FirstOrDefault(item => item.TurnId == turnId);
        var tool = turn?.Tools.FirstOrDefault(item => item.ToolCallId == toolCallId);
        if (turn is null || tool is null) return false;
        Select(turn, tool);
        return true;
    }

    internal ToolActivityTurnItem EnsureTurn(string turnId, string preview = "")
    {
        var existing = Turns.FirstOrDefault(item => item.TurnId == turnId);
        if (existing is not null)
        {
            if (!string.IsNullOrWhiteSpace(preview)) existing.Update(existing.State, preview);
            return existing;
        }
        var created = new ToolActivityTurnItem(turnId, Turns.Count + 1, "admitted", preview, string.Empty)
        {
            IsExpanded = true
        };
        Turns.Add(created);
        NotifyTurnsChanged();
        return created;
    }

    // Follow live calls while using the default selection. An explicit
    // selection remains stable while other calls update.
    internal void Upsert(
        ToolActivityTurnItem turn,
        string toolCallId,
        string name,
        string state,
        string request,
        string result,
        string output,
        string error)
    {
        var existing = turn.Tools.FirstOrDefault(item => item.ToolCallId == toolCallId);
        if (existing is null)
        {
            existing = new ToolActivityItem(turn.TurnId, toolCallId, name, state, request, result, output, error, string.Empty);
            turn.Tools.Add(existing);
            NotifyTurnsChanged();
        }
        else
        {
            existing.Update(name, state, request, result, output, error);
        }
        if (SelectedTool is null || (_followActiveTool && SelectedTurn?.IsActive == true && existing.IsActive))
            SetSelection(turn, existing);
    }

    internal void ReplaceAll(IEnumerable<ToolActivityTurnItem> turns)
    {
        Turns.Clear();
        foreach (var turn in turns) Turns.Add(turn);
        SelectDefault();
        NotifyTurnsChanged();
    }

    // Turn state changes the call counts shown in the summary.
    internal void NotifyTurnsChanged()
    {
        OnPropertyChanged(nameof(HasTurns));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(SelectedTitle));
    }

    private void SelectDefault()
    {
        _followActiveTool = true;
        var turn = Turns.LastOrDefault(item => item.IsActive && item.Tools.Any(tool => tool.IsActive))
            ?? Turns.LastOrDefault(item => item.Tools.Count > 0);
        var tool = turn?.Tools.LastOrDefault(item => item.IsActive) ?? turn?.Tools.FirstOrDefault();
        if (turn is null || tool is null)
        {
            SelectedTurn = null;
            SelectedTool = null;
            return;
        }
        SetSelection(turn, tool);
    }
}
