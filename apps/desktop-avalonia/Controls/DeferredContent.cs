using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Metadata;

namespace SunCode.Desktop.Controls;

// Builds its content the first time it is shown and keeps it afterwards. Every
// project window hosts many optional panels; building them eagerly allocates
// their whole styled control tree per window before the user ever opens them.
// Layout realizes the content once it is effectively visible. Turning this 
// control's own IsVisible on also realizes it synchronously, so a caller that
// opens a panel and immediately raises a view-model event still reaches the view.
public sealed class DeferredContent : Control
{
    [Content]
    public IDataTemplate? ContentTemplate { get; set; }
    
    internal Control? Child { get; private set; }

    internal Control? Realize()
    {
        if (Child is not null || ContentTemplate?.Build(null) is not { } child) return Child;
        Child = child;
        LogicalChildren.Add(child);
        VisualChildren.Add(child);
        InvalidateMeasure();
        return child;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && change.GetNewValue<bool>()) Realize();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Realize() is not { } child) return default;
        child.Measure(availableSize);
        return child.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child?.Arrange(new Rect(finalSize));
        return finalSize;
    }
}
