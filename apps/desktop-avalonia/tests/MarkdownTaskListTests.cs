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
        Assert.Single(VisibleMarkers(surface, "ListBlockBullet"));

        const string tasks = "- [x] Done\n- [ ] Next";
        await surface.Set(tasks);
        Assert.Empty(VisibleMarkers(surface, "ListBlockBullet"));
        Assert.Equal([true, false], surface.Descendants<CheckBox>().Select(box => box.IsChecked));
        Assert.All(surface.Descendants<CheckBox>(), box =>
        {
            Assert.False(box.Focusable);
            Assert.False(box.IsTabStop);
            Assert.False(box.IsHitTestVisible);
        });
        Assert.Equal(0, Assert.Single(surface.Descendants<MarkdownListGrid>()).ColumnSpacing);
        Assert.Equal(tasks, surface.Text.Markdown);

        await surface.Set(tasks + "\n- Ordinary item");
        Assert.Equal(2, Grid.GetRow(Assert.Single(VisibleMarkers(surface, "ListBlockBullet"))));
        Assert.True(Assert.Single(surface.Descendants<MarkdownListGrid>()).ColumnSpacing > 0);

        await surface.Set("- A replacement\n- Another");
        Assert.Empty(surface.Descendants<CheckBox>());
        Assert.Equal(2, VisibleMarkers(surface, "ListBlockBullet").Count());
    });

    [Fact]
    public Task NestedTasksKeepParentBulletsAndNumberedSteps() => ui.Run(async () =>
    {
        using var surface = new MarkdownRenderingTests.Surface(dark: true, width: 320);
        await surface.Set("- Parent\n  - [ ] Nested task\n  - Nested bullet\n\n1. [x] First\n2. Second");
        Assert.Equal(2, VisibleMarkers(surface, "ListBlockBullet").Count());
        Assert.Equal(2, VisibleMarkers(surface, "ListBlockNumber").Count());
        Assert.Equal(2, surface.Descendants<CheckBox>().Count());
    });

    private static IEnumerable<TextBlock> VisibleMarkers(MarkdownRenderingTests.Surface surface, string marker) =>
        surface.Descendants<TextBlock>().Where(block => block.IsEffectivelyVisible && block.Classes.Contains(marker));
}
