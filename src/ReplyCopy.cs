using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Vega
{
    internal sealed partial class Overlay
    {
        private sealed class ReplyCopy
        {
            internal readonly Button Button;
            internal readonly TextBlock Feedback = Text("", 12, Muted);
            private readonly DispatcherTimer feedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };

            internal ReplyCopy(string name, string success, Func<string> text, Action<string> write)
            {
                const string icon = "M 9,8 H 19 V 20 H 9 Z M 15,8 V 4 H 5 V 16 H 9";
                Button = MakeButton(name, DrawIcon(icon, 17, Muted), 36, 34, 8,
                    Brushes.Transparent, Brushes.Transparent, Hover);
                ToolTipService.SetShowsToolTipOnKeyboardFocus(Button, true);
                Feedback.Visibility = Visibility.Collapsed;
                AutomationProperties.SetLiveSetting(Feedback, AutomationLiveSetting.Polite);
                feedbackTimer.Tick += delegate { Reset(); };
                Button.IsVisibleChanged += delegate { if (!Button.IsVisible) Reset(); };
                Button.Click += delegate
                {
                    if (!Button.IsVisible || !Button.IsEnabled) return;
                    Reset();
                    try
                    {
                        write(text());
                        Feedback.Text = success;
                        Feedback.Foreground = FocusColor;
                    }
                    catch (ExternalException)
                    {
                        Feedback.Text = "No se pudo copiar. Inténtalo de nuevo.";
                        Feedback.Foreground = Ink;
                    }
                    Feedback.Visibility = Visibility.Visible;
                    Feedback.BringIntoView();
                    Announce(Feedback);
                    feedbackTimer.Start();
                };
            }

            private void Reset()
            {
                feedbackTimer.Stop();
                Feedback.Visibility = Visibility.Collapsed;
                Feedback.Text = "";
            }

            internal static FrameworkElement Code(string body, Action<string> write)
            {
                var action = new ReplyCopy("Copiar código", "Código copiado", () => body, write);
                action.Button.HorizontalAlignment = HorizontalAlignment.Right;
                var footer = new StackPanel();
                footer.Children.Add(action.Button);
                footer.Children.Add(action.Feedback);
                return footer;
            }
        }
    }
}
