using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Styling;
using LiveMarkdown.Avalonia;

namespace SunCode.Desktop.Controls;

public sealed class MarkdownText : ContentControl
{
    static MarkdownText() => MarkdownRendering.Initialize();

    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownText, string?>(nameof(Markdown));
    public static readonly StyledProperty<bool> IsSecondaryProperty =
        AvaloniaProperty.Register<MarkdownText, bool>(nameof(IsSecondary));

    private readonly ObservableStringBuilder _markdownBuilder = new();
    private readonly MarkdownRenderer _renderer = new();
    private string _renderedMarkdown = string.Empty;

    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    public bool IsSecondary
    {
        get => GetValue(IsSecondaryProperty);
        set => SetValue(IsSecondaryProperty, value);
    }

    public MarkdownText()
    {
        MarkdownSyntaxThemes.Register();
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        _renderer.MarkdownBuilder = _markdownBuilder;
        ActualThemeVariantChanged += HandleActualThemeVariantChanged;
        UpdateCodeBlockTheme();
        _renderer.AddHandler(
            CodeBlock.CopyingToClipboardEvent,
            HandleCopyingToClipboard,
            RoutingStrategies.Bubble,
            handledEventsToo: true);
        _renderer.AddHandler(
            MarkdownTextBlock.LinkClickEvent,
            HandleLinkClick,
            RoutingStrategies.Bubble,
            handledEventsToo: true);
        Content = _renderer;
    }
    
    private void HandleActualThemeVariantChanged(object? sender, EventArgs e) => UpdateCodeBlockTheme();

    private void UpdateCodeBlockTheme()
    {
        _renderer.CodeBlockCustomColorTheme = ActualThemeVariant == ThemeVariant.Dark 
            ? MarkdownSyntaxThemes.DarkName 
            : MarkdownSyntaxThemes.LightName;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MarkdownProperty) Render(change.NewValue as string);
        if (change.Property == IsSecondaryProperty) UpdatePresentation();
    }

    private void UpdatePresentation()
    {
        if (IsSecondary)
        {
            if (!_renderer.Classes.Contains("secondary")) _renderer.Classes.Add("secondary");
        }
        else
        {
            _renderer.Classes.Remove("secondary");
        }
    }

    private void Render(string? value)
    {
        var markdown = value ?? string.Empty;
        if (markdown.StartsWith(_renderedMarkdown, StringComparison.Ordinal))
        {
            _markdownBuilder.Append(markdown[_renderedMarkdown.Length..]);
            _renderedMarkdown = markdown;
            return;
        }

        _markdownBuilder.Clear();
        _markdownBuilder.Append(markdown);
        _renderedMarkdown = markdown;
    }

    private async void HandleLinkClick(object? sender, LinkClickedEventArgs e)
    {
        try
        {
            if (e.HRef is { IsAbsoluteUri: true, Scheme: "http" or "https" } url)
            {
                var launcher = TopLevel.GetTopLevel(_renderer)?.Launcher;
                if (launcher is not null)
                {
                    await launcher.LaunchUriAsync(url);
                }
            }
        }
        catch
        {
            // Ignore errors when opening links, as we don't want to crash the app for this
        }
    }

    private async void HandleCopyingToClipboard(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not CodeBlock block) return;
        e.Handled = true;
        await MarkdownCopy.CopyAsync(block, block.Code ?? block.Inlines.Text);
    }
}

internal static class MarkdownCopy
{
    // Each button owns its feedback until the timeout or a newer copy attempt.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> Attempts = new();

    internal static async Task CopyAsync(Control target, string? text, Action<bool?>? announce = null)
    {
        var attempt = new object();
        Attempts.AddOrUpdate(target, attempt);
        var copied = false;
        try
        {
            if (!string.IsNullOrEmpty(text) && TopLevel.GetTopLevel(target)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(text);
                copied = true;
            }
        }
        catch (Exception)
        {
            // A denied write must not display success or log the copied source.
        }
        if (!Attempts.TryGetValue(target, out var current) || current != attempt) return;
        target.Classes.Set("copy-success", copied);
        target.Classes.Set("copy-failed", !copied);
        announce?.Invoke(copied);
        await Task.Delay(1600);
        if (!Attempts.TryGetValue(target, out current) || current != attempt) return;
        Attempts.Remove(target);
        target.Classes.Remove("copy-success");
        target.Classes.Remove("copy-failed");
        announce?.Invoke(null);
    }
}
