using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using AvaloniaEdit.TextMate;
using Bergdahl.MqttPad.App.Services;
using Bergdahl.MqttPad.App.ViewModels;
using TextMateSharp.Grammars;

namespace Bergdahl.MqttPad.App.Views;

public partial class MainWindow : Window
{
    private const int PublishRowIndex = 2;
    private const double PublishPaneMinHeight = 180;

    // Links in the text and JSON views. AvaloniaEdit's default is pure blue, which is hard to read on the dark
    // background. These are VS Code's link colours, with a lighter blue in dark mode for the grey cards.
    private static readonly IBrush LightLinkBrush = new SolidColorBrush(Color.Parse("#006AB1"));
    private static readonly IBrush DarkLinkBrush = new SolidColorBrush(Color.Parse("#4FC1FF"));

    private readonly RegistryOptions _textMateOptions = new(ThemeName.LightPlus);
    private readonly TextMate.Installation _jsonHighlighting;

    // Height of the publish pane when it was last open, so reopening it restores the size.
    private GridLength _publishPaneHeight = new(300);

    // The message view whose image tab this window shows, and the payload its bitmap was decoded from.
    private MessageViewModel? _messageView;
    private ReadOnlyMemory<byte> _decodedImage;

    public MainWindow()
    {
        InitializeComponent();
        PublishContent.PropertyChanged += OnPublishContentPropertyChanged;
        UpdatePublishRow();

        TopicList.AddHandler(KeyDownEvent, OnTopicListKeyDown, RoutingStrategies.Tunnel);
        PublishContent.AddHandler(KeyDownEvent, OnPublishKeyDown, RoutingStrategies.Tunnel);

        _jsonHighlighting = JsonEditor.InstallTextMate(_textMateOptions);
        _jsonHighlighting.SetGrammar(_textMateOptions.GetScopeByLanguageId("json"));
        // The card shows through: TextMate themes would otherwise paint their own editor background.
        _jsonHighlighting.AppliedTheme += (_, _) => JsonEditor.Background = Brushes.Transparent;
        ActualThemeVariantChanged += (_, _) => UpdateEditorThemes();
        UpdateEditorThemes();

        DataContextChanged += (_, _) => WatchMessageView((DataContext as MainViewModel)?.MessageView);
    }

    private TopicTreeViewModel? Topics => (DataContext as MainViewModel)?.Topics;

    private PublishViewModel? Publish => (DataContext as MainViewModel)?.Publish;

    protected override void OnClosed(EventArgs e)
    {
        _jsonHighlighting.Dispose();
        WatchMessageView(null);
        base.OnClosed(e);
    }

    private void WatchMessageView(MessageViewModel? messageView)
    {
        if (_messageView is not null)
        {
            _messageView.PropertyChanged -= OnMessageViewPropertyChanged;
        }

        _messageView = messageView;
        if (_messageView is not null)
        {
            _messageView.PropertyChanged += OnMessageViewPropertyChanged;
        }

        UpdatePayloadImage();
    }

    private void OnMessageViewPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MessageViewModel.ImageData) or nameof(MessageViewModel.Tab))
        {
            UpdatePayloadImage();
        }
    }

    // Decodes the image payload while the image tab shows, so a camera topic sending pictures doesn't
    // cost anything on the other tabs. The bitmap is kept until the payload changes.
    private void UpdatePayloadImage()
    {
        var data = _messageView?.ImageData ?? ReadOnlyMemory<byte>.Empty;
        if (data.IsEmpty)
        {
            SetPayloadImage(null, data, failed: false);
        }
        else if (_messageView!.Tab == MessageTab.Image && !data.Equals(_decodedImage))
        {
            var bitmap = ImageDecoder.TryDecode(data);
            SetPayloadImage(bitmap, data, failed: bitmap is null);
        }
    }

    private void SetPayloadImage(Bitmap? bitmap, ReadOnlyMemory<byte> data, bool failed)
    {
        var previous = PayloadImageView.Source as Bitmap;
        PayloadImageView.Source = bitmap;
        previous?.Dispose();
        _decodedImage = data;
        ImageErrorText.IsVisible = failed;
    }

    private void UpdateEditorThemes()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        _jsonHighlighting.SetTheme(_textMateOptions.LoadTheme(dark ? ThemeName.DarkPlus : ThemeName.LightPlus));

        var linkBrush = dark ? DarkLinkBrush : LightLinkBrush;
        TextEditor.TextArea.TextView.LinkTextForegroundBrush = linkBrush;
        JsonEditor.TextArea.TextView.LinkTextForegroundBrush = linkBrush;
    }

    // Left and Right work like in a tree view: collapse or go to the parent, expand or go to the first child.
    private void OnTopicListKeyDown(object? sender, KeyEventArgs e)
    {
        if (Topics is not { SelectedRow: { } row } topics)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Right when row.HasChildren && !row.IsExpanded:
                topics.Expand(row);
                break;
            case Key.Right when row.IsExpanded:
                Select(topics, topics.Rows.IndexOf(row) + 1);
                break;
            case Key.Left when row.IsExpanded:
                topics.Collapse(row);
                break;
            case Key.Left when topics.ParentRow(row) is { } parent:
                Select(topics, topics.Rows.IndexOf(parent));
                break;
            case Key.Enter or Key.Space when row.HasChildren:
                topics.Toggle(row);
                break;
            case Key.Left or Key.Right:
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Select(TopicTreeViewModel topics, int index)
    {
        if (index < 0 || index >= topics.Rows.Count)
        {
            return;
        }

        topics.SelectedRow = topics.Rows[index];
        TopicList.ScrollIntoView(index);
    }

    private void OnTopicRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: TopicRowViewModel { HasChildren: true } row } && Topics is { } topics)
        {
            topics.Toggle(row);
            e.Handled = true;
        }
    }

    // Ctrl+Enter (⌘+Enter on the Mac) publishes from anywhere in the pane, the payload box included.
    private void OnPublishKeyDown(object? sender, KeyEventArgs e)
    {
        var shortcut = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (e.Key == Key.Enter && e.KeyModifiers == shortcut && Publish is { } publish)
        {
            if (publish.PublishCommand.CanExecute(null))
            {
                publish.PublishCommand.Execute(null);
            }

            e.Handled = true;
        }
    }

    private void OnHistorySelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (HistoryList.SelectedItem is PublishHistoryItem item && Publish is { } publish)
        {
            publish.UseHistoryEntryCommand.Execute(item);
            HistoryList.SelectedItem = null;
            HistoryButton.Flyout?.Hide();
        }
    }

    private void OnRecentTopicSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (RecentTopicsList.SelectedItem is string topic && Publish is { } publish)
        {
            publish.Topic = topic;
            RecentTopicsList.SelectedItem = null;
            RecentTopicsButton.Flyout?.Hide();
        }
    }

    private void OnHistoryClearClick(object? sender, RoutedEventArgs e) => HistoryButton.Flyout?.Hide();

    // AvaloniaEdit has no context menu of its own.
    private void OnPayloadCut(object? sender, RoutedEventArgs e) => PayloadEditor.Cut();

    private void OnPayloadCopy(object? sender, RoutedEventArgs e) => PayloadEditor.Copy();

    private void OnPayloadPaste(object? sender, RoutedEventArgs e) => PayloadEditor.Paste();

    private void OnPayloadSelectAll(object? sender, RoutedEventArgs e) => PayloadEditor.SelectAll();

    private void OnPublishContentPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty)
        {
            UpdatePublishRow();
        }
    }

    // A grid row with a splitter needs a fixed height, but a collapsed pane should only take
    // the height of its header. Switch the row between the two and hide the splitter when collapsed.
    private void UpdatePublishRow()
    {
        var row = RightPane.RowDefinitions[PublishRowIndex];
        if (PublishContent.IsVisible)
        {
            row.Height = _publishPaneHeight;
            row.MinHeight = PublishPaneMinHeight;
            PublishSplitter.IsVisible = true;
        }
        else
        {
            if (row.Height.IsAbsolute)
            {
                _publishPaneHeight = row.Height;
            }

            row.Height = GridLength.Auto;
            row.MinHeight = 0;
            PublishSplitter.IsVisible = false;
        }
    }
}
