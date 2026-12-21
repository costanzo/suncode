using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Markdig;
using Markdig.Extensions.Mathematics;
using Markdig.Syntax;
using CodeBlock = LiveMarkdown.Avalonia.CodeBlock;
using RaTeX.Avalonia;
using SunCode.Desktop.Controls;

namespace SunCode.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class MarkdownRenderingTests(AvaloniaUiFixture ui)
{
    [Theory]
    [InlineData("Inline $x^2$.")]
    [InlineData(@"Inline \(x^2\).")]
    [InlineData("$$\nx^2\n$$")]
    [InlineData("\\[\nx^2\n\\]")]
    [InlineData("$$\n\\begin{pmatrix}1&2\\\\3&4\\end{pmatrix}\n$$")]
    public Task MathDelimitersProduceNativeFormulas(string source) => ui.Run(async () =>
    {
        using var surface = new Surface();
        await surface.Set(source);
        Assert.True(MarkdownRendering.MathAvailable);
        var formula = Assert.Single(surface.Descendants<FormulaControl>());
        Assert.True(formula.IsVisible, string.Join("; ", surface.Descendants<MarkdownTextBlock>().Select(block => ToolTip.GetTip(block)).OfType<string>()));
        Assert.NotNull(formula.DisplayList);
        Assert.True(formula.DesiredSize.Width > 0);
        Assert.Equal(source, surface.Text.Markdown);
    });

    [Theory]
    [InlineData("flowchart LR\n A[Start] --> B[Finish]")]
    [InlineData("sequenceDiagram\n Alice->>Bob: Hello")]
    [InlineData("classDiagram\n Animal <|-- Duck")]
    [InlineData("stateDiagram-v2\n [*] --> Ready\n Ready --> [*]")]
    [InlineData("erDiagram\n CUSTOMER ||--o{ ORDER : places")]
    [InlineData("gantt\n title Release plan\n dateFormat YYYY-MM-DD\n section Build\n Design :done, design, 2026-11-01, 2d\n Implement :active, build, after design, 3d\n Release :milestone, release, after build, 0d")]
    public Task CommonDiagramsKeepCopyableSource(string diagram) => ui.Run(async () =>
    {
        using var surface = new Surface();
        await surface.Set($"```mermaid\n{diagram}\n```");
        var presenter = Assert.Single(surface.Descendants<MermaidDiagramView>());
        Assert.Equal(diagram, presenter.Text);
        Assert.Null(presenter.Error);
        Assert.True(presenter.Bounds.Width > 0);
        Assert.True(presenter.Bounds.Height > 0);
        Assert.NotNull(Assert.Single(surface.Descendants<Avalonia.Svg.Skia.Svg>()).SvgSource?.Picture);
        var disclosure = Assert.Single(surface.Descendants<Expander>());
        Assert.False(disclosure.IsExpanded);
        disclosure.IsExpanded = true;
        surface.Window.UpdateLayout();
        var source = Assert.Single(surface.Descendants<CodeBlock>());
        Assert.Equal(diagram, source.Code?.ReplaceLineEndings("\n"));
        Assert.True(source.IsEffectivelyVisible);
        Assert.NotNull(source.GetVisualDescendants().OfType<Button>().SingleOrDefault(button => button.Name == "PART_CopyButton"));
    });

    [Fact]
    public Task StreamingFenceShowsSourceThenDiagramAndRecoversAfterReplacement() => ui.Run(async () =>
    {
        using var surface = new Surface();
        const string open = "```mermaid\nflowchart LR\n A --> B";
        await surface.Set(open);
        Assert.True(Assert.Single(surface.Descendants<Expander>()).IsExpanded);
        Assert.DoesNotContain(surface.Descendants<MermaidDiagramView>(), presenter => presenter.IsEffectivelyVisible);
        await surface.Set(open + "\n```");
        Assert.False(Assert.Single(surface.Descendants<Expander>()).IsExpanded);
        Assert.True(Assert.Single(surface.Descendants<MermaidDiagramView>()).IsEffectivelyVisible);
        await surface.Set("```mermaid\nunsupportedDiagram\n A --> B\n```");
        var disclosure = Assert.Single(surface.Descendants<Expander>());
        disclosure.IsExpanded = true;
        surface.Window.UpdateLayout();
        Assert.Contains("unsupportedDiagram", Assert.Single(surface.Descendants<CodeBlock>()).Code);
        Assert.NotNull(Assert.Single(surface.Descendants<MermaidDiagramView>()).Error);
        await surface.Set("```mermaid\nunsupportedDiagram\n A --> B\n```\n\nTail");
        Assert.True(Assert.Single(surface.Descendants<Expander>()).IsExpanded);
        await surface.Set("Replacement $x^2$.");
        Assert.Empty(surface.Descendants<MermaidDiagramView>());
        Assert.Single(surface.Descendants<FormulaControl>());
        await surface.Set(null);
        Assert.Empty(surface.Descendants<FormulaControl>());
        Assert.Empty(surface.Descendants<MermaidDiagramView>());
    });

    [Fact]
    public Task GanttStreamsAndRebuildsForThemeAndReattachment() => ui.Run(async () =>
    {
        using var surface = new Surface(width: 320);
        const string diagram = "gantt\n title 发布计划\n dateFormat YYYY-MM-DD\n excludes weekends\n section 开发\n 设计 :done, a, 2026-11-01, 2d\n 实现 :active, b, after a, 3d\n 发布 :milestone, after b, 0d";
        await surface.Set($"```mermaid\n{diagram}");
        Assert.True(Assert.Single(surface.Descendants<Expander>()).IsExpanded);
        await surface.Set($"```mermaid\n{diagram}\n```");
        var view = Assert.Single(surface.Descendants<MermaidDiagramView>());
        Assert.Null(view.Error);
        Assert.Contains("发布计划", view.RenderedSvg);
        Assert.DoesNotContain("color-mix(", view.RenderedSvg);
        Assert.DoesNotContain("var(", view.RenderedSvg);
        var light = view.RenderedSvg;
        surface.Window.RequestedThemeVariant = ThemeVariant.Dark;
        surface.Window.UpdateLayout();
        Assert.NotEqual(light, view.RenderedSvg);
        Assert.True(Assert.Single(surface.Descendants<PanAndZoom>()).Bounds.Width <= 320);
        surface.Window.Content = null;
        surface.Window.Content = surface.Text;
        surface.Window.UpdateLayout();
        Assert.NotNull(view.RenderedSvg);
        await surface.Set("```mermaid\ngantt\n dateFormat YYYY-MM-DD\n Broken :a, 9999-12-31, 2d\n```");
        Assert.NotNull(Assert.Single(surface.Descendants<MermaidDiagramView>()).Error);
        Assert.Single(surface.Descendants<Expander>()).IsExpanded = true;
        surface.Window.UpdateLayout();
        Assert.Contains("9999-12-31", Assert.Single(surface.Descendants<CodeBlock>()).Code);
        await surface.Set($"```mermaid\n{diagram}\n```");
        Assert.Null(Assert.Single(surface.Descendants<MermaidDiagramView>()).Error);
    });

    [Fact]
    public Task DiagramSourceCopiesThroughTheExistingCodeTemplate() => ui.Run(async () =>
    {
        using var surface = new Surface();
        await surface.Set("```mermaid\nflowchart LR\n A --> B\n```");
        var renderer = Assert.IsType<MarkdownRenderer>(surface.Text.Content);
        Assert.Empty(renderer.EnumerateTextBlocks());
        Assert.Single(surface.Descendants<Expander>()).IsExpanded = true;
        surface.Window.UpdateLayout();
        var code = Assert.Single(surface.Descendants<CodeBlock>());
        Assert.Same(code.CodeTextBlock, Assert.Single(renderer.EnumerateTextBlocks()));
        renderer.SelectAll();
        Assert.Contains("A --> B", renderer.SelectedText);
        var button = Assert.Single(code.GetVisualDescendants().OfType<Button>(), item => item.Name == "PART_CopyButton");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var copied = await surface.Window.Clipboard!.TryGetTextAsync();
        Assert.Equal("flowchart LR\n A --> B", copied?.ReplaceLineEndings("\n"));
    });

    [Fact]
    public Task OpenMathBlockWaitsForItsClosingDelimiter() => ui.Run(async () =>
    {
        using var surface = new Surface(width: 320);
        const string open = "$$\nx_1+x_2+x_3+x_4+x_5+x_6+x_7+x_8+x_9+x_{10}+x_{11}+x_{12}";
        await surface.Set(open);
        var renderer = Assert.IsType<MarkdownRenderer>(surface.Text.Content);
        var presenter = Assert.Single(surface.Descendants<MathPresenter>());
        Assert.True(presenter.IsOpen);
        Assert.Empty(surface.Descendants<FormulaControl>());
        Assert.Same(presenter.Fallback, Assert.Single(renderer.EnumerateTextBlocks()));
        Assert.True(presenter.Fallback.IsEffectivelyVisible);
        Assert.Contains("x_1", presenter.Fallback.Text);
        await surface.Set(open + "\n$$");
        Assert.Empty(renderer.EnumerateTextBlocks());
        var formula = Assert.Single(surface.Descendants<FormulaControl>());
        Assert.True(formula.IsEffectivelyVisible);
        Assert.Equal(18, formula.FontSize);
        Assert.Contains(surface.Descendants<ScrollViewer>(), scroll => scroll.Extent.Width > scroll.Viewport.Width);
        Assert.True(surface.Text.Bounds.Width <= 320);
    });

    [Fact]
    public Task MissingGlyphsKeepReadableFormulaSource() => ui.Run(async () =>
    {
        using var surface = new Surface();
        await surface.Set(@"Inline $\text{中文}+x$.");
        var presenter = Assert.Single(surface.Descendants<MathPresenter>());
        if (presenter.IsRendered)
        {
            Assert.True(presenter.Formula.IsEffectivelyVisible);
            Assert.NotNull(presenter.Formula.DisplayList);
        }
        else
        {
            var fallback = Assert.Single(surface.Descendants<MarkdownTextBlock>(), block => block.Classes.Contains("Error"));
            Assert.Same(presenter.Fallback, fallback);
            Assert.True(fallback.IsEffectivelyVisible);
            Assert.Contains("中文", fallback.Text);
            Assert.NotNull(ToolTip.GetTip(fallback));
        }
    });

    [Fact]
    public Task InvalidFormulaRetainsSourceAndNextUpdateRecovers() => ui.Run(async () =>
    {
        using var surface = new Surface();
        await surface.Set("$$\n\\frac{1}{\n$$");
        var error = Assert.Single(surface.Descendants<MarkdownTextBlock>(), block => block.Classes.Contains("Error"));
        Assert.Contains(@"\frac{1}{", error.Text);
        Assert.NotNull(ToolTip.GetTip(error));
        Assert.True(error.TryFindResource("DangerBrush", error.ActualThemeVariant, out var danger));
        Assert.Same(danger, error.Foreground);
        await surface.Set("$$\n\\frac{1}{2}\n$$");
        Assert.DoesNotContain(surface.Descendants<MarkdownTextBlock>(), block => block.Classes.Contains("Error"));
        Assert.True(Assert.Single(surface.Descendants<FormulaControl>()).IsVisible);
    });

    [Theory]
    [InlineData(false, false, 14)]
    [InlineData(true, false, 14)]
    [InlineData(false, true, 12)]
    [InlineData(true, true, 12)]
    public Task ThemeAndSecondarySizingFollowTheReadingSurface(bool dark, bool secondary, double expectedSize) => ui.Run(async () =>
    {
        using var surface = new Surface(dark, width: 320);
        surface.Text.IsSecondary = secondary;
        await surface.Set("Inline $x^2$ and `code`.\n\n```mermaid\nflowchart LR\n A --> B\n```");
        var formula = Assert.Single(surface.Descendants<FormulaControl>());
        Assert.Equal(expectedSize, formula.FontSize);
        var renderer = (MarkdownRenderer)surface.Text.Content!;
        Assert.Equal(dark ? MarkdownSyntaxThemes.DarkName : MarkdownSyntaxThemes.LightName, renderer.CodeBlockCustomColorTheme);
        var pan = Assert.Single(surface.Descendants<PanAndZoom>());
        Assert.Equal(480, pan.MaxHeight);
        Assert.True(pan.Bounds.Width <= 320);
        surface.Window.RequestedThemeVariant = dark ? ThemeVariant.Light : ThemeVariant.Dark;
        surface.Window.UpdateLayout();
        Assert.Equal(dark ? MarkdownSyntaxThemes.LightName : MarkdownSyntaxThemes.DarkName, renderer.CodeBlockCustomColorTheme);
    });

    [Theory]
    [InlineData(1080, false)]
    [InlineData(360, true)]
    public Task ReadingColumnKeepsTheFirstHeadingFlushAndGroupsItsParagraph(int width, bool dark) => ui.Run(async () =>
    {
        using var surface = new Surface(dark, width);
        await surface.Set("# Heading\n\n" + string.Concat(Enumerable.Repeat("Readable text. ", 24)) +
            "\n\n## Subheading\n\nText with **emphasis** and `inline code`.\n\n### Details\n\nEnd.");
        var renderer = (MarkdownRenderer)surface.Text.Content!;
        Assert.Equal(0, renderer.TranslatePoint(default, surface.Text)!.Value.X);
        Assert.Equal(720, renderer.MaxWidth);
        Assert.InRange(renderer.Bounds.Width, 1, Math.Min(width, 720));
        var blocks = surface.Descendants<MarkdownTextBlock>().ToArray();
        Assert.Equal(6, blocks.Length);
        Assert.Equal([24d, 14, 19, 14, 16, 14], blocks.Select(block => block.FontSize));
        Assert.Equal(22.4, blocks[1].LineHeight);
        Assert.Equal(0, blocks[0].TranslatePoint(default, renderer)!.Value.Y);
        double Gap(int i) => blocks[i].TranslatePoint(default, renderer)!.Value.Y -
            blocks[i - 1].TranslatePoint(new Point(0, blocks[i - 1].Bounds.Height), renderer)!.Value.Y;
        Assert.True(Gap(2) > Gap(3));
        Assert.True(Gap(4) > Gap(5));
        Assert.InRange(Gap(3), 7, 9);
    });

    [Fact]
    public Task TableTypographyAndNestedQuoteInsetsSurviveTemplateChanges() => ui.Run(async () =>
    {
        using var surface = new Surface(width: 360);
        await surface.Set("> Outer\n>\n> > Inner\n\n| Name | Value |\n| --- | --- |\n| Item | 42 |");
        var quotes = surface.Descendants<MarkdownQuote>().ToArray();
        Assert.Equal([new Thickness(1), new Thickness(0)], quotes.Select(quote => quote.BorderThickness));
        Assert.Equal(new Thickness(12, 0, 0, 0), quotes[1].Padding);

        var cells = surface.Descendants<MarkdownTableCell>().ToArray();
        Assert.Equal(4, cells.Length);
        foreach (var cell in cells)
        {
            var text = Assert.Single(cell.GetVisualDescendants().OfType<MarkdownTextBlock>());
            Assert.Equal(cell.IsHeader ? 12 : 13, text.FontSize);
            Assert.Equal(cell.IsHeader ? 19 : 21, text.LineHeight);
            Assert.Equal(new Thickness(0), text.Margin);
            Assert.Equal(new Thickness(0, 0, 0, cell.IsLastRow ? 0 : 1), cell.BorderThickness);
        }
    });

    [Fact]
    public Task WideFencesAndTablesScrollInsideTheMessage() => ui.Run(async () =>
    {
        using var surface = new Surface(width: 320);
        var line = new string('a', 180);
        await surface.Set($"```text\n{line}\n```\n\n| First | Second | Third |\n| --- | --- | --- |\n| {line} | {line} | {line} |");
        var code = Assert.Single(surface.Descendants<CodeBlock>());
        var scroll = Assert.Single(code.GetVisualDescendants().OfType<ScrollViewer>(), item => item.Name == "PART_ScrollViewer");
        var tableControl = Assert.Single(surface.Descendants<MarkdownTable>());
        var table = Assert.Single(tableControl.GetVisualDescendants().OfType<ScrollViewer>(),
            item => item.Name == MarkdownTable.ScrollViewerPartName);
        foreach (var viewport in new[] { scroll, table })
        {
            Assert.True(viewport.Extent.Width > viewport.Viewport.Width);
            Assert.True(viewport.Bounds.Width <= 320);
        }
        Assert.Equal(13, code.CodeTextBlock!.FontSize);
        Assert.Equal(20, code.CodeTextBlock.LineHeight);
        Assert.Equal(line, code.Code);
    });

    [Fact]
    public Task CodeCopyUsesTheFenceBodyAndReportsClipboardAvailability() => ui.Run(async () =>
    {
        using var surface = new Surface(width: 320);
        await surface.Set("```csharp\nvar x = 1;\n```");
        var code = Assert.Single(surface.Descendants<CodeBlock>());
        var copy = Assert.Single(surface.Descendants<Button>(), item => item.Name == "PART_CopyButton");
        copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(code.Code, await surface.Window.Clipboard!.TryGetTextAsync());
        Assert.Contains("copy-success", code.Classes);
        Assert.True(Assert.Single(surface.Descendants<Viewbox>(), item => item.Name == "CheckGlyph").IsVisible);
        var detached = new Button();
        var feedback = MarkdownCopy.CopyAsync(detached, "unavailable");
        Assert.Contains("copy-failed", detached.Classes);
        Assert.DoesNotContain("copy-success", detached.Classes);
        await feedback;
        Assert.DoesNotContain("copy-failed", detached.Classes);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (code.Classes.Contains("copy-success")) await Task.Delay(10, timeout.Token);
        Assert.False(Assert.Single(surface.Descendants<Viewbox>(), item => item.Name == "CheckGlyph").IsVisible);
    });

    [Fact]
    public Task NormalMarkdownTemplateSelectionAndReattachmentStillWork() => ui.Run(async () =>
    {
        using var surface = new Surface();
        await surface.Set("# Heading\n\nBody with **bold** and [link](https://example.com).\n\n```csharp\nvar x = 1;\n```");
        var code = Assert.Single(surface.Descendants<CodeBlock>());
        Assert.Equal("var x = 1;", code.Code);
        Assert.Same(code.CodeTextBlock, Assert.Single(code.GetVisualDescendants().OfType<MarkdownTextBlock>()));
        Assert.Equal(code.Code, code.CodeTextBlock.Inlines!.Text);
        var renderer = (MarkdownRenderer)surface.Text.Content!;
        renderer.SelectAll();
        Assert.True(renderer.CanCopy);
        Assert.Contains("Heading", renderer.SelectedText);
        Assert.Contains("var x = 1;", renderer.SelectedText);
        surface.Window.Content = null;
        surface.Window.Content = surface.Text;
        await surface.Set("Reattached $y^2$.");
        Assert.Single(surface.Descendants<FormulaControl>());
        Assert.False(renderer.CanCopy);
    });

    [Fact]
    public Task SourceMathNodesRemainReadableWithoutNativeRendering() => ui.Run(() =>
    {
        MarkdownRendering.Initialize();
        var renderer = new MarkdownRenderer();
        var documentNode = new DocumentNode(renderer);
        var document = Markdown.Parse("Inline $x^2$.\n\n$$\nx+y\n$$", MarkdownUpdateProducer.DefaultPipeline);
        var mathInline = document.Descendants<MathInline>().Single();
        var inline = new SourceMathInlineNode();
        var change = new ObservableStringBuilderChangedEventArgs(0, 100, 100, 1);
        inline.Update(documentNode, mathInline, change, CancellationToken.None);
        Assert.Equal("x^2", ((Run)inline.Inline).Text);
        var block = new SourceMathBlockNode();
        block.Update(documentNode, document.Descendants<MathBlock>().Single(), change, CancellationToken.None);
        Assert.Equal("x+y", ((MarkdownTextBlock)block.Control).Text);
    });

    internal sealed class Surface : IDisposable
    {
        private readonly Application _application = Application.Current!;
        private readonly FluentTheme _theme = new();
        private readonly StyleInclude _styles = new(new Uri("avares://SunCode/")) { Source = new("avares://SunCode/Styles/Application/MarkdownStyles.axaml") };
        private readonly ResourceInclude _resources = new(new Uri("avares://SunCode/")) { Source = new("avares://SunCode/Styles/Application/ThemeResources.axaml") };
        public MarkdownText Text { get; } = new();
        public Window Window { get; }

        public Surface(bool dark = false, double width = 700)
        {
            _application.Styles.Add(_theme);
            _application.Resources.MergedDictionaries.Add(_resources);
            _application.Styles.Add(_styles);
            Window = new Window { Width = width, Height = 700, Content = Text, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            Window.Show();
        }

        public IEnumerable<T> Descendants<T>() where T : Visual => Text.GetVisualDescendants().OfType<T>();

        public async Task Set(string? source)
        {
            Text.Markdown = source;
            var renderer = (MarkdownRenderer)Text.Content!;
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (renderer.RenderedTextProjection?.SourceVersion != renderer.MarkdownBuilder!.Version)
            {
                Assert.True(DateTime.UtcNow < deadline, "Markdown update did not finish.");
                await Task.Delay(10);
                Window.UpdateLayout();
            }
            Window.UpdateLayout();
        }

        public void Dispose()
        {
            Window.Close();
            _application.Styles.Remove(_styles);
            _application.Styles.Remove(_theme);
            _application.Resources.MergedDictionaries.Remove(_resources);
        }
    }
}
