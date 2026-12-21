using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SunCode.Desktop.Models;
using SunCode.Desktop.ViewModels;

namespace SunCode.Desktop.Views.ProjectWorkspace.Review;

public sealed partial class ToolActivityViewer : UserControl
{
    private bool _followingOutput = true;
    private bool _scrollingOutput;
    private readonly DispatcherTimer _copyFeedbackTimer = new() { Interval = TimeSpan.FromMilliseconds(1800) };
    private ToolActivityItem? _observedTool;
    private ToolActivityViewModel? _observedViewModel;

    public ToolActivityViewer()
    {
        InitializeComponent();
        _copyFeedbackTimer.Tick += (_, _) => ClearCopyFeedback();
        OutputScroller.ScrollChanged += OutputScrollChanged;
        DataContextChanged += (_, _) => ObserveViewModel();
    }

    private DesktopViewModel ViewModel => (DesktopViewModel)DataContext!;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ObserveViewModel();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ClearCopyFeedback();
        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged -= ViewModelPropertyChanged;
            _observedViewModel.DetailFocusRequested -= RevealSelectedTool;
        }
        if (_observedTool is not null) _observedTool.PropertyChanged -= ToolPropertyChanged;
        _observedViewModel = null;
        _observedTool = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void ToolSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.OfType<ToolActivityItem>().FirstOrDefault() is { } tool)
        {
            if (!ReferenceEquals(ViewModel.ToolActivity.SelectedTool, tool)) ViewModel.ToolActivity.Select(tool);
        }
        else if (e.AddedItems.OfType<ToolActivityTurnItem>().FirstOrDefault() is { } turn)
        {
            ViewModel.ToolActivity.ToggleTurn(turn);
        }
        ObserveSelectedTool();
    }

    private void ObserveViewModel()
    {
        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged -= ViewModelPropertyChanged;
            _observedViewModel.DetailFocusRequested -= RevealSelectedTool;
        }
        _observedViewModel = (DataContext as DesktopViewModel)?.ToolActivity;
        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged += ViewModelPropertyChanged;
            _observedViewModel.DetailFocusRequested += RevealSelectedTool;
        }
        ObserveSelectedTool();
    }

    private void RevealSelectedTool()
    {
        var activity = _observedViewModel;
        var tool = activity?.SelectedTool;
        Dispatcher.UIThread.Post(() =>
        {
            if (tool is null || !ReferenceEquals(_observedViewModel, activity)
                || !ReferenceEquals(activity?.SelectedTool, tool) || !IsEffectivelyVisible) return;
            UpdateLayout();
            ToolTree.SelectedItem = tool;
            var row = ToolTree.GetVisualDescendants().OfType<TreeViewItem>()
                .FirstOrDefault(item => ReferenceEquals(item.DataContext, tool));
            row?.BringIntoView();
            ToolDetailHeading.Focus();
            ToolDetailScroll.Offset = default;
        }, DispatcherPriority.Loaded);
    }

    private void ViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ToolActivityViewModel.SelectedTool)) ObserveSelectedTool();
    }

    private void ObserveSelectedTool()
    {
        if (!ReferenceEquals(_observedTool, _observedViewModel?.SelectedTool)) ClearCopyFeedback();
        if (_observedTool is not null) _observedTool.PropertyChanged -= ToolPropertyChanged;
        _observedTool = _observedViewModel?.SelectedTool;
        if (_observedTool is not null) _observedTool.PropertyChanged += ToolPropertyChanged;
        _followingOutput = true;
        QueueOutputScroll();
    }

    private void ToolPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ToolActivityItem.Output) or nameof(ToolActivityItem.HasOutput)) QueueOutputScroll();
    }

    private void OutputScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (_scrollingOutput) return;
        var distance = OutputScroller.Extent.Height - OutputScroller.Viewport.Height - OutputScroller.Offset.Y;
        if (Math.Abs(e.OffsetDelta.Y) > 0.1) _followingOutput = distance <= 20;
    }

    private void QueueOutputScroll()
    {
        if (!_followingOutput) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_followingOutput) return;
            _scrollingOutput = true;
            OutputScroller.Offset = new Vector(OutputScroller.Offset.X, Math.Max(0, OutputScroller.Extent.Height - OutputScroller.Viewport.Height));
            _scrollingOutput = false;
        }, DispatcherPriority.Background);
    }

    private async void CopyToolActivity(object? sender, RoutedEventArgs e)
    {
        var activity = _observedViewModel;
        if (activity?.SelectedTool is not { } tool || activity.SelectedDetails() is not { } details) return;
        ClearCopyFeedback();
        var copied = false;
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(details);
                copied = true;
            }
        }
        catch (Exception)
        {
            // Clipboard access can be denied. Show the error without logging tool payloads.
        }
        if (!ReferenceEquals(activity, _observedViewModel) || !ReferenceEquals(tool, activity.SelectedTool)) return;
        ToolCopySuccess.IsVisible = copied;
        ToolCopyFailure.IsVisible = !copied;
        _copyFeedbackTimer.Start();
    }

    private void ClearCopyFeedback()
    {
        _copyFeedbackTimer.Stop();
        ToolCopySuccess.IsVisible = false;
        ToolCopyFailure.IsVisible = false;
    }

    private void CloseToolActivity(object? sender, RoutedEventArgs e) => ViewModel.Layout.ToolActivityVisible = false;
}
