using Avalonia.Controls;
using LiveMarkdown.Avalonia;

namespace SunCode.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class MarkdownTaskListTests(AvaloniaUiFixture ui)
{
    [Fact]
    public Task StreamingTasksReplaceTheirOwnBulletsAndKeepTheOriginalSource() => ui.Run(async () =>
    {
        using var surface = new MarkdownRenderingTests.Surface(width: 320);
        await surface.Set("- [");
        Assert.Equal("•", Assert.Single(VisibleMarkers(surface)).Text);

        const string tasks = "- [x] Done\n- [ ] Next";
        await surface.Set(tasks);
        Assert.Empty(VisibleMarkers(surface));
        Assert.Equal([true, false], surface.Descendants<CheckBox>().Select(box => box.IsChecked));
        Assert.All(surface.Descendants<CheckBox>(), box =>
        {
            Assert.False(box.Focusable);
            Assert.False(box.IsTabStop);
            Assert.False(box.IsHitTestVisible);
        });
        Assert.Equal([0d, 0d], surface.Descendants<MarkdownListItem>().Select(item => item.Bounds.X));
        Assert.Equal(tasks, surface.Text.Markdown);

        await surface.Set(tasks + "\n- Ordinary item");
        var bullet = Assert.Single(VisibleMarkers(surface));
        Assert.Equal("•", bullet.Text);
        Assert.Equal(2, Grid.GetRow(Assert.IsType<MarkdownListMarker>(bullet.TemplatedParent)));
        var indent = Assert.Single(surface.Descendants<MarkdownListItem>().Select(item => item.Bounds.X).Distinct());
        Assert.True(indent > 0);

        await surface.Set("- A replacement\n- Another");
        Assert.Empty(surface.Descendants<CheckBox>());
        Assert.Equal(["•", "•"], VisibleMarkers(surface).Select(block => block.Text));
    });

    [Fact]
    public Task NestedTasksKeepParentBulletsAndNumberedSteps() => ui.Run(async () =>
    {
        using var surface = new MarkdownRenderingTests.Surface(dark: true, width: 320);
        await surface.Set("- Parent\n  - [ ] Nested task\n  - Nested bullet\n\n1. [x] First\n2. Second");
        Assert.Equal(["•", "◦", "1.", "2."], VisibleMarkers(surface).Select(block => block.Text));
        Assert.Equal(2, surface.Descendants<CheckBox>().Count());
        var renderer = Assert.IsType<MarkdownRenderer>(surface.Text.Content);
        renderer.SelectAll();
        Assert.Contains("Nested task", renderer.SelectedText);
        Assert.Contains("First", renderer.SelectedText);
    });

    private static IEnumerable<TextBlock> VisibleMarkers(MarkdownRenderingTests.Surface surface) =>
        surface.Descendants<TextBlock>().Where(block => block.IsEffectivelyVisible && block.TemplatedParent is MarkdownListMarker);
}
