using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SunCode.Desktop.ViewModels;
using SunCode.Desktop.Views.ProjectWorkspace.Review;

namespace SunCode.Desktop.Views.ProjectWorkspace;

public sealed partial class ProjectWorkspace
{
    private WorkspaceLayoutViewModel? _observedLayout;
    private Control? _overlayTrigger;

    private void ObserveWorkspaceLayout(bool detaching = false)
    {
        if (_observedLayout is not null) _observedLayout.PropertyChanged -= LayoutChanged;
        _overlayTrigger = null;
        _observedLayout = !detaching && this.IsAttachedToVisualTree()
            ? (DataContext as DesktopViewModel)?.Layout : null;
        if (_observedLayout is not null) _observedLayout.PropertyChanged += LayoutChanged;
    }

    private void LayoutChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WorkspaceLayoutViewModel.OverlayVisible) ||
            sender is not WorkspaceLayoutViewModel layout) return;
        if (layout.OverlayVisible)
            _overlayTrigger ??= TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;

        // The deferred panel and its keyboard targets must be laid out before focus moves.
        Dispatcher.UIThread.Post(() =>
        {
            if (_observedLayout != layout) return;
            if (layout.ReviewOverlay)
            {
                if (ViewModel.IsReviewWaiting && ReviewSidebarHost.Child is AgentSidebar sidebar)
                    sidebar.FocusPendingRequest(ViewModel.HasPendingApproval);
                else CloseReviewButton.Focus();
            }
            else if (layout.DrawerOverlay)
            {
                // Explicit tool and trace navigation focuses the matching detail itself.
                if (!DrawerLayer.IsKeyboardFocusWithin)
                    DrawerLayer.GetVisualDescendants().OfType<Button>()
                        .FirstOrDefault(button => button.IsEffectivelyVisible && button.IsEffectivelyEnabled)?.Focus();
            }
            else
            {
                var target = _overlayTrigger;
                _overlayTrigger = null;
                if (target is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && target.Focus()) return;
                (layout.CompactFooter ? FooterReviewButton : ReviewGutterButton).Focus();
            }
        }, DispatcherPriority.Loaded);
    }

    private void ShowPendingReview(object? sender, RoutedEventArgs e) => Layout.ShowReview();

    private void DismissOverlay(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = Layout.DismissOverlay();
    }
}
