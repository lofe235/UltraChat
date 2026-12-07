using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace OnyxChat;

/// <summary>
/// Мост между AutomationServer и окном: состояние, поиск элементов,
/// нажатия и вызовы методов ViewModel.
/// </summary>
public partial class MainWindow
{
    private AutomationServer? _automation;

    private void StartAutomationIfEnabled()
    {
        var raw = Environment.GetEnvironmentVariable("ONYX_AUTOMATION_PORT");
        if (string.IsNullOrWhiteSpace(raw))
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "--automation");
            if (index >= 0)
            {
                raw = index + 1 < args.Length && int.TryParse(args[index + 1], out _)
                    ? args[index + 1]
                    : "8123";
            }
        }

        if (!int.TryParse(raw, out var port) || port <= 0) return;

        try
        {
            _automation = new AutomationServer(this, port);
            _automation.Start();
        }
        catch
        {
            _automation = null;
            return;
        }

        Closed += (_, _) => _automation?.Dispose();
    }

    public object AutomationState()
    {
        return Dispatcher.Invoke(() => new Dictionary<string, object?>
        {
            ["window"] = new Dictionary<string, object?>
            {
                ["width"] = ActualWidth,
                ["height"] = ActualHeight,
                ["state"] = WindowState.ToString(),
                ["title"] = Title,
            },
            ["auth"] = new Dictionary<string, object?>
            {
                ["open"] = _vm.AuthOpen,
                ["mode"] = _vm.Mode.ToString(),
            },
            ["page"] = _vm.Page,
            ["settingsOpen"] = _vm.SettingsOpen,
            ["settingsError"] = _vm.SettingsError,
            ["settingsInfo"] = _vm.SettingsInfo,
            ["busy"] = _vm.SettingsBusy,
            ["profile"] = new Dictionary<string, object?>
            {
                ["name"] = _vm.Profile.Name,
                ["email"] = _vm.Profile.Email,
                ["theme"] = _vm.Profile.Theme,
                ["banner"] = _vm.Profile.Banner,
                ["bannerUrl"] = _vm.Profile.BannerUrl,
                ["chatBackground"] = _vm.Profile.ChatBackground,
                ["chatBackgroundUrl"] = _vm.Profile.ChatBackgroundUrl,
                ["avatarUrl"] = _vm.Profile.AvatarUrl,
            },
            ["draft"] = new Dictionary<string, object?>
            {
                ["chatBackground"] = _vm.DraftChatBackground,
                ["chatBackgroundUrl"] = _vm.DraftChatBackgroundUrl,
            },
            ["view"] = new Dictionary<string, object?>
            {
                ["chatBackground"] = _vm.ChatBackgroundView,
                ["chatBackgroundUrl"] = _vm.ChatBackgroundUrlView,
            },
            ["chat"] = new Dictionary<string, object?>
            {
                ["has"] = _vm.HasChat,
                ["title"] = _vm.SelectedChat?.Title,
                ["messages"] = _vm.SelectedChat?.Messages.Count ?? 0,
            },
            ["online"] = _vm.IsOnline,
            ["chats"] = _vm.Chats.Count,
        });
    }

    public object AutomationElements()
    {
        return Dispatcher.Invoke(() =>
        {
            var list = new List<object>();

            void Walk(DependencyObject node)
            {
                if (node is FrameworkElement fe && !string.IsNullOrEmpty(fe.Name))
                {
                    Point position;
                    try
                    {
                        position = fe.TranslatePoint(new Point(0, 0), this);
                    }
                    catch
                    {
                        position = new Point();
                    }

                    list.Add(new Dictionary<string, object?>
                    {
                        ["name"] = fe.Name,
                        ["type"] = fe.GetType().Name,
                        ["visible"] = fe.IsVisible,
                        ["enabled"] = fe.IsEnabled,
                        ["x"] = Math.Round(position.X, 1),
                        ["y"] = Math.Round(position.Y, 1),
                        ["width"] = Math.Round(fe.ActualWidth, 1),
                        ["height"] = Math.Round(fe.ActualHeight, 1),
                        ["text"] = fe switch
                        {
                            TextBlock tb => tb.Text,
                            TextBox tbx => tbx.Text,
                            PasswordBox pb => pb.Password.Length > 0 ? "***" : "",
                            ContentControl cc when cc.Content is string s => s,
                            _ => null,
                        },
                        ["checked"] = fe is RadioButton rb ? rb.IsChecked : null,
                    });
                }

                var count = VisualTreeHelper.GetChildrenCount(node);
                for (var i = 0; i < count; i++)
                    Walk(VisualTreeHelper.GetChild(node, i));
            }

            Walk(this);
            return list;
        });
    }

    public void AutomationInvoke(string name)
    {
        Dispatcher.Invoke(() =>
        {
            var element = FindName(name) as FrameworkElement
                          ?? FindVisualByName(name)
                          ?? throw new InvalidOperationException($"элемент '{name}' не найден");

            switch (element)
            {
                case RadioButton radio:
                    radio.IsChecked = true;
                    radio.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, radio));
                    break;
                case ButtonBase button:
                    button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
                    break;
                default:
                    throw new InvalidOperationException(
                        $"элемент '{name}' типа {element.GetType().Name} не нажимается");
            }
        });
    }

    public Task AutomationCallAsync(string method, JsonElement args)
    {
        var operation = Dispatcher.InvokeAsync(async () =>
        {
            string Arg(string key)
            {
                if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(key, out var value))
                    return "";
                return value.ValueKind == JsonValueKind.String
                    ? value.GetString() ?? ""
                    : value.ToString();
            }

            switch (method)
            {
                case "show":
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                    break;

                case "openSettings":
                    _vm.OpenSettings();
                    break;

                case "closeSettings":
                    _vm.CloseSettings();
                    break;

                case "nav":
                    _vm.Page = Arg("page");
                    break;

                case "selectChat":
                {
                    var key = Arg("title");
                    var chat = _vm.Chats.FirstOrDefault(c =>
                                   string.Equals(c.Title, key, StringComparison.OrdinalIgnoreCase))
                               ?? _vm.Chats.FirstOrDefault(c => c.Id == key)
                               ?? throw new InvalidOperationException($"чат '{key}' не найден");
                    _vm.Page = "chats";
                    _vm.SelectedChat = chat;
                    break;
                }

                case "setBackground":
                    _vm.UseChatBackgroundPreset(Arg("preset"));
                    break;

                case "clearBackground":
                    _vm.ClearChatBackgroundPhoto();
                    break;

                case "save":
                    await _vm.SaveProfileAsync();
                    break;

                case "send":
                    _vm.NewText = Arg("text");
                    _vm.Send();
                    break;

                case "notify":
                    _vm.PreviewNotification(Arg("name"), Arg("text"));
                    break;

                case "scrollSettings":
                {
                    ScrollViewer target = _vm.SettingsTab switch
                    {
                        "appearance" => AppearanceTabPanel,
                        "security" => SecurityTabPanel,
                        _ => ProfileTabPanel,
                    };
                    target.ScrollToEnd();
                    break;
                }

                default:
                    throw new InvalidOperationException($"неизвестный метод '{method}'");
            }
        });

        return operation.Task.Unwrap();
    }

    public void AutomationSet(string path, JsonElement value)
    {
        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Null => "",
            _ => value.ToString(),
        };

        Dispatcher.Invoke(() =>
        {
            switch (path)
            {
                case "DraftChatBackground": _vm.DraftChatBackground = text; break;
                case "DraftChatBackgroundUrl": _vm.DraftChatBackgroundUrl = text; break;
                case "DraftTheme": _vm.DraftTheme = text; break;
                case "DraftBanner": _vm.DraftBanner = text; break;
                case "DraftAvatar": _vm.DraftAvatar = text; break;
                case "DraftName": _vm.DraftName = text; break;
                case "DraftBio": _vm.DraftBio = text; break;
                case "NewText": _vm.NewText = text; break;
                case "Profile.ChatBackground": _vm.Profile.ChatBackground = text; break;
                case "Profile.ChatBackgroundUrl": _vm.Profile.ChatBackgroundUrl = text; break;
                case "Profile.Theme": _vm.Profile.Theme = text; _vm.DraftTheme = text; break;
                case "DeleteFlowOpen": _vm.DeleteFlowOpen = bool.TryParse(text, out var open) && open; break;
                case "DeleteStage": _vm.DeleteStage = int.TryParse(text, out var stage) ? stage : 0; break;
                case "DeleteInfo": _vm.DeleteInfo = text; break;
                case "DeleteError": _vm.DeleteError = text; break;
                case "DeleteCountdown": _vm.DeleteCountdown = int.TryParse(text, out var seconds) ? seconds : 0; break;
                case "DeleteFeedback": _vm.DeleteFeedback = text; break;
                default:
                    throw new InvalidOperationException($"поле '{path}' не поддерживается");
            }
        });
    }

    public string AutomationClickAt(double x, double y)
    {
        return Dispatcher.Invoke(() =>
        {
            var hit = InputHitTest(new Point(x, y)) as DependencyObject;
            while (hit != null && hit is not ButtonBase)
                hit = VisualTreeHelper.GetParent(hit);

            if (hit is not ButtonBase button) return "none";

            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
            return string.IsNullOrEmpty(button.Name) ? button.GetType().Name : button.Name;
        });
    }

    private FrameworkElement? FindVisualByName(string name)
    {
        FrameworkElement? found = null;

        void Walk(DependencyObject node)
        {
            if (found != null) return;
            if (node is FrameworkElement fe && fe.Name == name)
            {
                found = fe;
                return;
            }

            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++)
                Walk(VisualTreeHelper.GetChild(node, i));
        }

        Walk(this);
        return found;
    }
}
