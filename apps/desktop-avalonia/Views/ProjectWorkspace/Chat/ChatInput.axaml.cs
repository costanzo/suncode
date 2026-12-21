using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SunCode.Desktop.Controls;
using SunCode.Desktop.Infrastructure;
using SunCode.Desktop.Models;
using SunCode.Desktop.ViewModels;

namespace SunCode.Desktop.Views.ProjectWorkspace.Chat;

public sealed partial class ChatInput : UserControl
{
    private const int MaxAttachments = 3;
    private const int ThumbnailEdge = 96;
    private const int MaxImageBytes = 20 * 1024 * 1024;
    private const long MaxImagePixels = 50_000_000;
    private DesktopViewModel? _subscribedViewModel;
    private const string DropActiveClass = "drop-active";
    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".avif"
    };
    private bool _selectorRefreshQueued;
    private bool _selectorRefreshInProgress;

    /// <summary>
    /// Raised when the expanded composer should be shown. The modal itself is
    /// hosted by ProjectWorkspace so its backdrop can cover the full window.
    /// </summary>
    public event EventHandler? ExpandedComposerRequested;

    public ChatInput()
    {
        InitializeComponent();
        ComposerInput.AddHandler(KeyDownEvent, ComposerKeyDown, RoutingStrategies.Tunnel);
        ComposerInput.AddHandler(TextBox.PastingFromClipboardEvent, ComposerPaste);
        SizeChanged += (_, e) => DraftStopLabel.IsVisible = e.NewSize.Width > 410;
        QueueUndoNotice.PropertyChanged += (_, change) =>
        {
            if (change.Property == IsPointerOverProperty || change.Property == IsKeyboardFocusWithinProperty)
                UpdateUndoPause();
        };
        AddHandler(DragDrop.DragOverEvent, ComposerDragOver);
        AddHandler(DragDrop.DropEvent, ComposerDrop);
        AddHandler(DragDrop.DragLeaveEvent, ComposerDragLeave);
        DataContextChanged += (_, _) => RebindViewModelSubscriptions();
        AttachedToVisualTree += (_, _) => RebindViewModelSubscriptions();
    }

    private DesktopViewModel ViewModel => (DesktopViewModel)DataContext!;

    private async void AddAttachment(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanAttachImages || ViewModel.ComposerAttachments.Count >= MaxAttachments) return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = LocalizationService.GetString("LocAddImages", "Add images"),
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType(LocalizationService.GetString("LocImages", "Images"))
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.gif", "*.webp", "*.bmp", "*.avif"],
                    MimeTypes = ["image/*"]
                }
            ]
        });

        foreach (var file in files.Take(MaxAttachments - ViewModel.ComposerAttachments.Count))
        {
            await AddImageFromFileAsync(file);
        }
    }

    private void RemoveAttachment(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ComposerAttachment attachment) return;
        _ = ViewModel.RemoveSessionImageAsync(attachment);
    }

    private async void PreviewAttachment(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ComposerAttachment attachment) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        Bitmap? bitmap = null;
        try
        {
            bitmap = File.Exists(attachment.StoragePath)
                ? new Bitmap(attachment.StoragePath)
                : attachment.Preview;

            var preview = new Window
            {
                Title = attachment.Name,
                Width = 720,
                Height = 560,
                MinWidth = 360,
                MinHeight = 280,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = this.FindResource("SurfaceRaisedBrush") as IBrush,
                Content = new Border
                {
                    Margin = new Thickness(18),
                    Padding = new Thickness(1),
                    Background = this.FindResource("FieldBrush") as IBrush,
                    BorderBrush = this.FindResource("BorderBrush") as IBrush,
                    BorderThickness = new Thickness(1),
                    Child = new Image
                    {
                        Source = bitmap,
                        Stretch = Avalonia.Media.Stretch.Uniform
                    }
                }
            };
            await preview.ShowDialog(owner);
        }
        finally
        {
            if (bitmap is not null && !ReferenceEquals(bitmap, attachment.Preview))
            {
                bitmap.Dispose();
            }
        }
    }

    private async void ComposerAction(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.CanSubmit)
        {
            await ViewModel.SubmitTurnAsync();
        }
        else if (ViewModel.IsComposerStopAction)
        {
            await ViewModel.CancelTurnAsync();
        }
    }

    private async void SteerQueuedInput(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not QueuedInputItem item) return;
        await ViewModel.SteerQueuedInputAsync(item);
    }

    private async void TakeQueuedInput(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not QueuedInputItem item) return;
        var sessionId = ViewModel.SelectedSession?.SessionId;
        await ViewModel.TakeQueuedInputAsync(item);
        if (ViewModel.SelectedSession?.SessionId == sessionId) FocusComposer();
    }

    private async void RemoveQueuedInput(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not QueuedInputItem item) return;
        await ViewModel.RemoveQueuedInputAsync(item);
    }

    private async void UndoRemoveQueuedInput(object? sender, RoutedEventArgs e) =>
        await ViewModel.UndoRemoveQueuedInputAsync();

    private void UpdateUndoPause() =>
        _subscribedViewModel?.SetQueueUndoPaused(QueueUndoNotice.IsPointerOver || QueueUndoNotice.IsKeyboardFocusWithin);

    private void ToggleQueueCollapsed(object? sender, RoutedEventArgs e) =>
        ViewModel.QueuedInputsCollapsed = !ViewModel.QueuedInputsCollapsed;

    private void ToggleQueuedInputText(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not QueuedInputItem item) return;
        item.IsExpanded = !item.IsExpanded;
    }

    private void ExpandComposer(object? sender, RoutedEventArgs e) =>
        ExpandedComposerRequested?.Invoke(this, EventArgs.Empty);

    private async void StopTurn(object? sender, RoutedEventArgs e) =>
        await ViewModel.CancelTurnAsync();

    private void ConfigureProvider(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedModel is not { } model || TopLevel.GetTopLevel(this) is not Window owner) return;
        (Application.Current as App)?.ShowSettings(owner, ComposerInput, providerId: model.Provider);
    }

    private void SwitchModel(object? sender, RoutedEventArgs e) => ModelSelector.OpenMenu();

    internal void FocusComposer()
    {
        // Closing the session dialog restores its prior focus at input priority.
        // Queue this afterward so a newly created session lands in its composer.
        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is DesktopViewModel viewModel && viewModel.CanCompose)
            {
                ComposerInput.Focus();
            }
        }, DispatcherPriority.Background);
    }

    private void ModelSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ModelSelector.SelectedItem?.Value is not ModelItem selected) return;

        // Resolve back to the ViewModel-owned instance. The selector rebuilds
        // presentation items whenever model data changes, so its item payload
        // must not become a second source of model state.
        var model = ViewModel.Models.FirstOrDefault(item => item.Id == selected.Id) ?? selected;
        ViewModel.SelectComposerModel(model);
    }

    private void ReasoningSelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        ViewModel.SelectedReasoningEffort = ReasoningSelector.SelectedItem?.Value as string;

    private async void ComposerKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
        if (ComposerInput.FindDescendantOfType<TextPresenter>()?.PreeditText is { Length: > 0 }) return;
        if (!ViewModel.CanSubmit) return;

        e.Handled = true;
        ViewModel.ComposerText = ComposerInput.Text ?? string.Empty;
        await ViewModel.SubmitTurnAsync();
    }

    private async void ComposerPaste(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox
            || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard
            || !ViewModel.CanAttachImages
            || ViewModel.ComposerAttachments.Count >= MaxAttachments)
        {
            return;
        }
        try
        {
            var bitmap = await clipboard.TryGetBitmapAsync();
            if (bitmap is null) return;
                using (bitmap)
            {
                using var originalStream = new MemoryStream();
                bitmap.Save(originalStream, PngBitmapEncoderOptions.Default);
                var bytes = originalStream.ToArray();
                if (bytes.Length > MaxImageBytes) throw new InvalidDataException("Image exceeds the 20 MB limit.");
                ValidatePixelCount(bitmap);
                await IngestImageBytesAsync(
                    $"clipboard-{DateTimeOffset.Now:yyyyMMdd-HHmmss}.png",
                    "clipboard",
                    null,
                    "png",
                    bytes);
            }
            e.Handled = true;
        }
        catch (Exception exception)
        {
            ViewModel.ReportPresentationError($"Could not read image from clipboard: {exception.Message}");
        }
    }

    private static async Task<byte[]> ReadImageBytesAsync(Stream stream)
    {
        if (stream.CanSeek && stream.Length > MaxImageBytes)
            throw new InvalidDataException("Image exceeds the 20 MB limit.");

        using var memory = new MemoryStream(stream.CanSeek ? (int)Math.Min(stream.Length, MaxImageBytes) : 0);
        var buffer = new byte[64 * 1024];
        while (true)
        {
            var read = await stream.ReadAsync(buffer);
            if (read == 0) break;
            if (memory.Length + read > MaxImageBytes)
                throw new InvalidDataException("Image exceeds the 20 MB limit.");
            await memory.WriteAsync(buffer.AsMemory(0, read));
        }
        if (memory.Length == 0) throw new InvalidDataException("Image is empty.");
        return memory.ToArray();
    }

    private static byte[] CreateThumbnailBytes(byte[] bytes)
    {
        using var original = new Bitmap(new MemoryStream(bytes, writable: false));
        ValidatePixelCount(original);
        var scale = Math.Min(1d, ThumbnailEdge / (double)Math.Max(original.PixelSize.Width, original.PixelSize.Height));
        var width = Math.Max(1, (int)Math.Round(original.PixelSize.Width * scale));
        var height = Math.Max(1, (int)Math.Round(original.PixelSize.Height * scale));
        using var thumbnail = original.CreateScaledBitmap(new PixelSize(width, height), BitmapInterpolationMode.HighQuality);
        using var stream = new MemoryStream();
        thumbnail.Save(stream, PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }

    private static void ValidatePixelCount(Bitmap bitmap)
    {
        var pixels = (long)bitmap.PixelSize.Width * bitmap.PixelSize.Height;
        if (pixels <= 0 || pixels > MaxImagePixels)
            throw new InvalidDataException("Image dimensions are too large.");
    }

    private static string ExtensionFromName(string name)
    {
        var extension = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
        return string.IsNullOrWhiteSpace(extension) ? "png" : extension;
    }
    
    private static bool IsImageName(string name) => 
        AllowedImageExtensions.Contains(Path.GetExtension(name));
    
    private void ComposerDragOver(object? sender, DragEventArgs e)
    {
        if (!CanAcceptDrop(e.DataTransfer, out _))
        {
            ComposerSurface.Classes.Remove(DropActiveClass);
            e.DragEffects = DragDropEffects.None;
            return;
        }
        ComposerSurface.Classes.Add(DropActiveClass);
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }
    
    private void ComposerDragLeave(object? sender, DragEventArgs e)
    {
        ComposerSurface.Classes.Remove(DropActiveClass);
    }
    
    private async void ComposerDrop(object? sender, DragEventArgs e)
    {
        ComposerSurface.Classes.Remove(DropActiveClass);
        if (!CanAcceptDrop(e.DataTransfer, out var files))
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }
        
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;

        if (TryGetExplorerPayload(e.DataTransfer, out var payload) && payload is not null)
        {
            if (IsImageName(payload.Name))
            {
                await AddImageFromPathAsync(payload.Name, payload.Path, payload.DependencyId);
            }
            else
            {
                InsertExplorerMention(payload);
            }

            return;
        }
        
        // OS file drop
        foreach (var file in files)
        {
            if (IsImageName(file.Name))
            {
                await AddImageFromFileAsync(file);
            }
            else if (file.TryGetLocalPath() is { Length: > 0 } localPath)
            {
                InsertLocalFileMention(localPath);
            }
        }
    }

    private bool CanAcceptDrop(IDataTransfer data, out IReadOnlyList<IStorageFile> files)
    {
        files = Array.Empty<IStorageFile>();

        if (TryGetExplorerPayload(data, out _))
        {
            return true;
        }

        if (!data.Contains(DataFormat.File)) return false;
        var items = data.TryGetFiles();
        if (items is null || items.Length == 0) return false;
        
        var hasImage = items.OfType<IStorageFile>().Any(file => IsImageName(file.Name));
        var hasMentionable = items.OfType<IStorageFile>().Any(file => !IsImageName(file.Name) && !string.IsNullOrWhiteSpace(file.TryGetLocalPath()));
        
        if (hasImage && !ViewModel.CanAttachImages) return false;
        if (!hasImage && !hasMentionable) return false;
        if (!hasImage && !ViewModel.CanCompose) return false;

        files = items.OfType<IStorageFile>().ToArray();
        return true;
    }

    private static bool TryGetExplorerPayload(IDataTransfer data, out ExplorerDragPayload? payload)
    {
        payload = null;
        if (!data.Contains(DataFormat.Text)) return false;
        var text = data.TryGetValue(DataFormat.Text);
        payload = ExplorerDragPayload.Deserialize(text);
        return payload is not null;
    }

    private void InsertExplorerMention(ExplorerDragPayload payload)
    {
        if (!ViewModel.CanCompose) return;
        var node = new ExplorerNode(payload.Name, payload.Path, payload.Kind, payload.DependencyId);
        InsertTokenAtCaret(ComposerMentionEngine.FormatExplorerReference(node));
    }
    
    private void InsertLocalFileMention(string localPath)
    {
        if (!ViewModel.CanCompose) return;
        InsertTokenAtCaret(ComposerMentionEngine.FormatLocalReference(ViewModel.SelectedProject?.CanonicalRoot, localPath));
    }

    private void InsertTokenAtCaret(string token)
    {
        var current = ComposerInput.Text ?? string.Empty;
        var caret = ComposerInput.CaretIndex;
        var prefix = caret > 0 && caret <= current.Length && !IsBoundarySeparator(current, caret - 1)
            ? " "
            : string.Empty;
        var suffix = caret < current.Length && !IsBoundarySeparator(current, caret) ? " " : string.Empty;
        var inserted = prefix + token + suffix;
        var next = current.Insert(caret, inserted);
        ComposerInput.Text = next;
        ComposerInput.CaretIndex = caret + inserted.Length;
        ViewModel.ComposerText = next;
        ComposerInput.Focus();
    }
    
    private static bool IsBoundarySeparator(string text, int index) =>
        index < 0 || index >= text.Length || text[index] is ' ' or '\t' or '\n' or '\r';

    private async Task AddImageFromFileAsync(IStorageFile file)
    {
        if (!ViewModel.CanAttachImages || ViewModel.ComposerAttachments.Count >= MaxAttachments) return;
        await IngestImageAsync(
            file.Name,
            file.TryGetLocalPath(),
            file.OpenReadAsync);
    }

    private async Task AddImageFromPathAsync(string name, string relativePath, string? dependencyId)
    {
        if (!ViewModel.CanAttachImages || ViewModel.ComposerAttachments.Count >= MaxAttachments) return;
        if (dependencyId is not null) return;
        var root = ViewModel.SelectedProject?.CanonicalRoot;
        if (string.IsNullOrWhiteSpace(root)) return;
        var absolute = System.IO.Path.Combine(root, relativePath == "." ? string.Empty : relativePath);
        var absolutePath = System.IO.Path.GetFullPath(absolute);
        // Explorer payloads are project-relative; reject anything that resolves
        // outside the project root (absolute paths or ".." traversal).
        if (!IsUnderRoot(root, absolutePath)) return;
        if (!System.IO.File.Exists(absolutePath)) return;

        await IngestImageAsync(
            name,
            absolutePath,
            () => Task.FromResult<Stream>(System.IO.File.OpenRead(absolutePath)));
    }

    private static bool IsUnderRoot(string root, string fullPath)
    {
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var normalizedRoot = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(root));
        if (string.Equals(fullPath, normalizedRoot, comparison)) return false;
        return fullPath.StartsWith(normalizedRoot + System.IO.Path.DirectorySeparatorChar, comparison);
    }

    /// <summary>
    /// Shared file/explorer ingest: open, read with the size limit, then hand
    /// off to <see cref="IngestImageBytesAsync"/>. Failures are reported per image.
    /// </summary>
    private async Task IngestImageAsync(string name, string? localPath, Func<Task<Stream>> openStream)
    {
        try
        {
            await using var stream = await openStream();
            var bytes = await ReadImageBytesAsync(stream);
            await IngestImageBytesAsync(name, "file", localPath, ExtensionFromName(name), bytes);
        }
        catch (Exception exception)
        {
            ViewModel.ReportPresentationError($"Could not load image '{name}': {exception.Message}");
        }
    }

    /// <summary>Builds the thumbnail off the UI thread and registers the session image.</summary>
    private async Task IngestImageBytesAsync(string name, string source, string? localPath, string extension, byte[] bytes)
    {
        var thumbnail = await Task.Run(() => CreateThumbnailBytes(bytes));
        await ViewModel.AddSessionImageAsync(name, source, localPath, extension, bytes, thumbnail);
    }

    private void RebindViewModelSubscriptions()
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.SetQueueUndoPaused(false);
            _subscribedViewModel.Models.CollectionChanged -= ModelDataChanged;
            _subscribedViewModel.Providers.CollectionChanged -= ModelDataChanged;
            _subscribedViewModel.PropertyChanged -= ViewModelPropertyChanged;
        }

        _subscribedViewModel = DataContext as DesktopViewModel;
        if (_subscribedViewModel is null)
        {
            return;
        }

        _subscribedViewModel.Models.CollectionChanged += ModelDataChanged;
        _subscribedViewModel.Providers.CollectionChanged += ModelDataChanged;
        _subscribedViewModel.PropertyChanged += ViewModelPropertyChanged;
        RefreshSelectors();
    }

    private void ModelDataChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        QueueRefreshSelectors();

    private void ViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DesktopViewModel.HasRemovedQueuedInput)) UpdateUndoPause();
        if (e.PropertyName is nameof(DesktopViewModel.SelectedModel) or nameof(DesktopViewModel.SelectedReasoningEffort)
            or nameof(DesktopViewModel.ComposerCredentialHint))
        {
            QueueRefreshSelectors();
        }
    }

    private void QueueRefreshSelectors()
    {
        if (_selectorRefreshQueued) return;
        _selectorRefreshQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _selectorRefreshQueued = false;
            RefreshSelectors();
        }, DispatcherPriority.Background);
    }

    private void RefreshSelectors()
    {
        if (_selectorRefreshInProgress) return;
        if (DataContext is not DesktopViewModel viewModel)
        {
            return;
        }

        _selectorRefreshInProgress = true;
        try
        {
        var groups = viewModel.Providers
            .Select(provider => new SCComboBoxGroup(
                provider.DisplayName,
                viewModel.ModelsForProvider(provider.Id)
                    .Select(model => new SCComboBoxItem(model.Display, model))
                    .ToArray(),
                provider.Configured ? null : LocalizationService.GetString("LocApiKeyRequired", "API key required")))
            .ToArray();
        ModelSelector.GroupSource = groups;
        ModelSelector.SelectedItem = groups
            .SelectMany(group => group.Items)
            .FirstOrDefault(item => item.Value is ModelItem model && model.Id == viewModel.SelectedModel?.Id);

        var effortItems = viewModel.ReasoningEffortOptions
            .Select(option => new SCComboBoxItem(option.ToUpperInvariant(), option))
            .ToArray();
        ReasoningSelector.ItemsSource = effortItems;
        ReasoningSelector.SelectedItem = effortItems.FirstOrDefault(item => Equals(item.Value, viewModel.SelectedReasoningEffort));
        }
        finally
        {
            _selectorRefreshInProgress = false;
        }
    }
}
