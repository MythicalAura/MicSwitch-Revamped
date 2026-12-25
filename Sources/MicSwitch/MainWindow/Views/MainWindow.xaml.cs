using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using log4net;

namespace MicSwitch.MainWindow.Views
{
    /// <summary>
    ///     Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow
    {
        private static readonly IFluentLog Log = typeof(MainWindow).PrepareLogger();
        private readonly CompositeDisposable anchors = new();

        public MainWindow(IAppArguments appArguments)
        {
            using var sw = new BenchmarkTimer("MainWindow", Log);
            Log.Debug($"Initializing MainWindow for process {appArguments.ProcessId}");
            InitializeComponent();

            this.LogWndProc("MainWindow").AddTo(anchors);

            // The built-in MahApps title drag is unreliable on this window: the title content control
            // loses its mouse capture right away, and the window commands band covers the drag thumb,
            // so title bar gestures are handled at the window level instead.
            PreviewMouseLeftButtonDown += OnTitleBarMouseLeftButtonDown;
            PreviewMouseRightButtonDown += OnTitleBarMouseRightButtonDown;

            sw.Step($"BAML loaded");
        }

        private void OnTitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || WindowState != WindowState.Normal)
                return;

            if (e.GetPosition(this).Y > TitleBarHeight || IsInteractiveElement(e.OriginalSource as DependencyObject))
                return;

            e.Handled = true;
            if (e.ClickCount == 2)
            {
                WindowState = WindowState.Maximized;
                return;
            }

            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // the button may have been released before the drag started
            }
        }

        private void OnTitleBarMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.GetPosition(this).Y > TitleBarHeight || IsInteractiveElement(e.OriginalSource as DependencyObject))
                return;

            e.Handled = true;
#pragma warning disable 618
            ControlzEx.Windows.Shell.SystemCommands.ShowSystemMenuPhysicalCoordinates(this,
                PointToScreen(new Point(BorderThickness.Left, TitleBarHeight + BorderThickness.Top)));
#pragma warning restore 618
        }

        /// <summary>
        ///     Checks whether the click originated from an interactive control (buttons, checkboxes etc.),
        ///     so those keep their own click handling instead of being treated as a title bar drag.
        /// </summary>
        private static bool IsInteractiveElement(DependencyObject node)
        {
            while (node != null && node is not Window)
            {
                switch (node)
                {
                    case ButtonBase: // covers buttons, toggles, radio buttons etc.
                    case ComboBox:
                    case ListBoxItem:
                    case MenuItem:
                    case Hyperlink:
                        return true;
                    case FrameworkElement fe when fe.Name == "PART_Icon":
                        return true;
                }

                node = VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node);
            }

            return false;
        }
        
        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Log.Debug($"MainWindow unloaded");
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            Log.Debug($"MainWindow loaded");
        }

        private void OnClosed(object sender, EventArgs e)
        {
            Log.Debug($"MainWindow closed");
            anchors.Dispose();
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            Log.Debug($"MainWindow is closing");
        }
    }
}