using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;

namespace Bebekon.App;
public partial class MainWindow : Window
{
    private readonly MainViewModel vm;
    private readonly Forms.NotifyIcon tray;
    private readonly System.Drawing.Icon icon;
    public bool ForceExit { get; set; }
    public MainWindow(MainViewModel vm)
    {
        InitializeComponent(); this.vm = vm; DataContext = vm;
        SidebarHost.Width = vm.SidebarWidth.Value;
        SidebarHost.SizeChanged += (_, e) => UpdateSidebarVisuals(e.NewSize.Width);
        UpdateSidebarVisuals(SidebarHost.Width);
        icon = new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory, "resources", "bebekon.ico"));
        tray = new() { Icon = icon, Text = "Bebekon VPN", Visible = true };
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowWindow);
        tray.BalloonTipClicked += (_, _) => Dispatcher.Invoke(ShowWindow);
        tray.ContextMenuStrip = new(); tray.ContextMenuStrip.Opening += (_, _) => BuildMenu();
        vm.StatusChanged += OnStatus; vm.PropertyChanged += OnChanged; vm.UpdateFound += OnUpdateFound;
        Closing += OnClosing;
        Activated += (_, _) => Dispatcher.BeginInvoke(TryShowUpdate, System.Windows.Threading.DispatcherPriority.Loaded);
        vm.SetDashboardVisible(false);
        IsVisibleChanged += (_, _) => VisibilityChanged();
        StateChanged += (_, _) => VisibilityChanged();
        Dialogs.ModalStateChanged += TryShowUpdate;
        SourceInitialized += (_, _) => { NativeChrome.Apply(this); NativeChrome.KeepMaximizedInWorkArea(this); };
    }
    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.UpdateBusy) && !vm.UpdateBusy) TryShowUpdate();
        if (e.PropertyName == nameof(MainViewModel.UpdateOverlayOpen) && !vm.UpdateOverlayOpen) PageContent.Focus();
        if (e.PropertyName == nameof(MainViewModel.Page)) Motion.Reveal(PageContent);
        if (e.PropertyName == nameof(MainViewModel.SidebarWidth))
        {
            var from = SidebarHost.ActualWidth; var target = vm.SidebarWidth.Value;
            var animation = Motion.Enabled && IsVisible && from > 0 && Math.Abs(from - target) > .5
                ? new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(210))
                    { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop }
                : null;
            SidebarHost.BeginAnimation(WidthProperty, animation);
            SidebarHost.Width = target;
        }
    }
    private void UpdateSidebarVisuals(double width)
    {
        // Derive both effects from the rendered width, including when a click reverses the transition.
        var progress = Math.Clamp((width - MainViewModel.CompactSidebarWidth) /
            (MainViewModel.FullSidebarWidth - MainViewModel.CompactSidebarWidth), 0, 1);
        SidebarRotation.Angle = 180 * progress;
        SidebarTitle.Opacity = Math.Clamp((progress - .78) / .22, 0, 1);
        SidebarTitle.Visibility = progress <= .78 ? Visibility.Collapsed : Visibility.Visible;
    }
    private void VisibilityChanged()
    {
        vm.SetDashboardVisible(IsVisible && WindowState != WindowState.Minimized);
        TryShowUpdate();
    }
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || vm.UpdateOverlayOpen || e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control) return;
        if (FindSearch(PageContent) is not { } search) return;
        search.BringIntoView();
        search.Focus(); search.SelectAll();
        e.Handled = true;
    }
    private static TextBox? FindSearch(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is TextBox field && field.Style == Application.Current.Resources["SearchBox"]) return field;
            if (FindSearch(child) is { } nested) return nested;
        }
        return null;
    }
    private void OnStatus()
    {
        tray.Text = "Bebekon VPN · " + vm.FooterLabel;
        if (vm.Settings.Notifications && !IsVisible && vm.State is ConnectionState.Connected or ConnectionState.Error) tray.ShowBalloonTip(3000, "Bebekon VPN", vm.StatusLabel, vm.Connected ? Forms.ToolTipIcon.Info : Forms.ToolTipIcon.Warning);
    }
    private void OnUpdateFound()
    {
        if (vm.Settings.Notifications && !IsVisible) tray.ShowBalloonTip(5000, "Bebekon VPN", vm.UpdateNotice, Forms.ToolTipIcon.Info);
        TryShowUpdate();
    }
    internal void TryShowUpdate()
    {
        if (IsVisible && IsActive && WindowState != WindowState.Minimized && !Dialogs.ModalOpen && vm.CanPromptForUpdate)
            vm.PresentUpdate();
    }
    internal Forms.ContextMenuStrip BuildMenu()
    {
        var menu = tray.ContextMenuStrip!;
        // Disposing an owned ToolStripItem removes it from Items. Enumerate a
        // snapshot so reopening the tray menu cannot invalidate its enumerator.
        var previousItems = menu.Items.Cast<Forms.ToolStripItem>().ToArray();
        foreach (var item in previousItems) item.Dispose();
        menu.Items.Clear();
        var connect = menu.Items.Add(vm.ConnectLabel); connect.Enabled = vm.ToggleConnect.CanExecute(null); connect.Click += (_, _) => vm.ToggleConnect.Execute(null);
        menu.Items.Add(I18n.T("Текущий сервер: ", "Current server: ") + vm.ServerLabel).Enabled = false;
        var servers = new Forms.ToolStripMenuItem(I18n.T("Выбрать сервер", "Choose a server"));
        foreach (var s in vm.DisplayServers.Take(100)) { var item = new Forms.ToolStripMenuItem(s.Name) { Checked = s == vm.SelectedServer, Enabled = s.Supported }; item.Click += (_, _) => vm.SelectedServer = s; servers.DropDownItems.Add(item); } menu.Items.Add(servers);
        var profiles = new Forms.ToolStripMenuItem(I18n.T("Профиль: ", "Profile: ") + vm.ActiveProfile.Name);
        foreach (var p in vm.Data.Profiles) { var item = new Forms.ToolStripMenuItem(p.Name) { Checked = p == vm.ActiveProfile }; item.Click += (_, _) => vm.ActiveProfile = p; profiles.DropDownItems.Add(item); } menu.Items.Add(profiles);
        menu.Items.Add(new Forms.ToolStripSeparator()); menu.Items.Add(I18n.T("Открыть", "Open")).Click += (_, _) => ShowWindow(); menu.Items.Add(I18n.T("Выход", "Exit")).Click += async (_, _) => await ExitAsync();
        return menu;
    }
    internal void ShowWindow()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        WindowSurface.InvalidateVisual();
        Activate();
        TryShowUpdate();
    }
    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (ForceExit) { Dialogs.ModalStateChanged -= TryShowUpdate; vm.StatusChanged -= OnStatus; vm.PropertyChanged -= OnChanged; vm.UpdateFound -= OnUpdateFound; vm.Dispose(); tray.Visible = false; tray.ContextMenuStrip?.Dispose(); tray.Dispose(); icon.Dispose(); return; }
        e.Cancel = true;
        if (vm.Settings.MinimizeToTray) Hide();
        else
        {
            // Close cannot be called a second time from the original Closing event.
            await System.Windows.Threading.Dispatcher.Yield();
            await ExitAsync();
        }
    }
    private bool exiting;
    private async Task ExitAsync()
    {
        if (exiting || ForceExit) return;
        exiting = true;
        try { await vm.StopScansAsync(); if (vm.Connected || vm.ConnectionBusy) await vm.DisconnectAsync(); }
        catch (Exception e) { exiting = false; vm.Report(e); ShowWindow(); return; }
        ForceExit = true; Close(); Application.Current.Shutdown();
    }
}
