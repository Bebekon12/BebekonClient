using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Bebekon.App;
/// <summary>Explicit developer-only render harness; synthetic fixtures never enter the user's settings.</summary>
internal static class SmokeHarness
{
    private static readonly string Root = FindRoot();
    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent) if (File.Exists(Path.Combine(dir.FullName, "Bebekon.sln"))) return Path.Combine(dir.FullName, "artifacts", "ui-smoke");
        return Path.Combine(Path.GetTempPath(), "Bebekon-QA", "ui-smoke");
    }
    public static MainViewModel CreateViewModel()
    {
        Directory.CreateDirectory(Root);
        var store = new StateStore(Path.Combine(Root, "test-user"));
        var data = new AppState();
        foreach (var name in new[] { "🇱🇻 Латвия", "DE Германия", "EU Hysteria", "LT Литва", "LT Литва — YouTube", "LV Латвия #2", "NL Нидерланды", "NL Нидерланды #2", "SE Швеция" }) data.Servers.Add(VlessParser.Parse("vless://" + Guid.NewGuid() + "@127.0.0.1:9?security=none&type=tcp#" + Uri.EscapeDataString(name)));
        data.Servers[1].Type = "vmess";
        data.Servers[2].Type = "hysteria2"; data.Servers[2].Security = "tls"; data.Servers[2].Password = "fixture-secret"; data.Servers[2].Fingerprint = "";
        data.Servers[3].Type = "shadowsocks"; data.Servers[3].Cipher = "aes-128-gcm"; data.Servers[3].Password = "fixture-secret";
        data.Servers[4].Type = "trojan"; data.Servers[4].Security = "tls"; data.Servers[4].Password = "fixture-secret";
        data.Servers[5].Transport = "xhttp";
        data.Servers[6].Type = "hysteria"; data.Servers[6].Security = "tls"; data.Servers[6].Password = "fixture-secret"; data.Servers[6].UpMbps = 100; data.Servers[6].DownMbps = 100; data.Servers[6].Fingerprint = "";
        data.Servers[7].Type = "trusttunnel"; data.Servers[7].Security = "tls"; data.Servers[7].Transport = "http3"; data.Servers[7].Sni = "localhost"; data.Servers[7].Password = "fixture-secret";
        data.Servers[7].TrustTunnel = new() { Username = "fixture", Addresses = ["127.0.0.1:9"] };
        data.Subscriptions.Add(new() { Name = "UI test fixture", Source = "https://example.invalid/private-token", ServerCount = data.Servers.Count });
        foreach (var server in data.Servers) server.SubscriptionId = data.Subscriptions[0].Id;
        data.SelectedServerId = data.Servers[0].Id;
        data.Profiles[0].Rules.Add(new() { Name = "OpenAI / ChatGPT", Values = ["openai.com", "chatgpt.com", "oaistatic.com", "oaiusercontent.com"] });
        data.Profiles[0].Rules.Add(new() { Name = "Claude / Anthropic", Values = ["claude.ai", "anthropic.com"] });
        data.Profiles[0].Rules.Add(new() { Name = "Telegram", Kind = RuleKind.Application, Values = ["Telegram.exe"] });
        data.Settings.TunnelMode = TunnelMode.Proxy;
        data.Settings.AccentColor = "Cyan"; data.Settings.DesignVersion = 0;
        store.Save(data);
        var vm = new MainViewModel(store);
        if (vm.AccentColor != "Blue" || store.Load().Settings.DesignVersion != 1) throw new InvalidOperationException("Existing settings must adopt the Night Track theme once.");
        vm.AccentColor = "Violet"; vm.Dispose();
        vm = new MainViewModel(store, new ServiceClient(), null, async (server, mode, _, ct, started) =>
        {
            started?.Invoke();
            await Task.Delay(65, ct);
            if (mode == LatencyMode.Tcp) return new(null, mode, DateTimeOffset.UtcNow);
            return new(Math.Max(8, 320 - 27 * server.Port % 300), mode, DateTimeOffset.UtcNow);
        });
        if (vm.ListMode) throw new InvalidOperationException("The initial layout must use two server columns.");
        vm.Settings.EnabledIntegrations = ["netbird"];
        typeof(MainViewModel).GetMethod("ShowNetBird", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(vm, [new NetBirdStatus(true, "Connected", "192.0.2.31", null, [])]);
        typeof(MainViewModel).GetProperty(nameof(vm.Uplink))!.SetValue(vm, "Wi-Fi");
        if (vm.AccentColor != "Violet") throw new InvalidOperationException("A later custom accent must survive restart.");
        vm.AccentColor = "Blue";
        vm.MapOrigin = new GeoPoint(37.6, 55.7); // Deterministic map fixture; never saved or queried in QA.
        if (vm.Settings.TunnelMode != TunnelMode.Tun) throw new InvalidOperationException("Startup must select TUN even after a prior proxy session.");
        if (vm.LatencyIndex != 1) throw new InvalidOperationException("Recommended HTTPS GET latency must be the default.");
        foreach (var server in vm.Data.Servers) if (CountryInfo.Resolve(server.Name) is not { } code || FlagView.GetImage(code) is null) throw new InvalidOperationException("Every known fixture country must have a bundled flag.");
        return vm;
    }
    public static async Task RunAsync(MainWindow window, MainViewModel vm)
    {
        await Task.Delay(400); var report = new List<string> { "Startup selects TUN after a saved proxy session." };
        var address = new AddressButton { Address = "192.0.2.10" };
        var fields = ((StackPanel)address.Content).Children.OfType<TextBlock>().Single();
        if (fields.Text.Contains(address.Address) || Equals(address.ToolTip, address.Address)) throw new InvalidOperationException("IP must start hidden.");
        var peer = new System.Windows.Automation.Peers.ButtonAutomationPeer(address);
        ((System.Windows.Automation.Provider.IInvokeProvider)peer).Invoke();
        await Task.Yield();
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        if (fields.Text != address.Address) throw new InvalidOperationException("Activating the eye must reveal the current address.");
        address.Address = "192.0.2.11";
        if (fields.Text == address.Address || Equals(address.ToolTip, address.Address)) throw new InvalidOperationException("A new IP must be hidden again.");
        CheckTrayMenu(window, vm, report);
        await CheckCaptionButtonsAsync(window, vm, report);
        await CheckWindowRestorationAsync(window, vm, report);
        await ConnectionChecks.RunAsync(Path.Combine(Root, "connection-regression"));
        await CheckRefreshOrderAsync(report);
        await CheckStaleLatencyAsync(report);
        await CheckLiveLatencySortingAsync(report);
        CheckNetworkEditors(report);
        var hiddenSub = vm.Data.Subscriptions[0]; var selectedBeforeHide = vm.SelectedServer;
        vm.ToggleSubscriptionVisibility.Execute(hiddenSub);
        if (vm.ServerRows.Count != 0 || vm.SelectedServer != selectedBeforeHide || vm.Data.Servers.Count == 0) throw new InvalidOperationException("Hiding a subscription must only affect its visible servers.");
        if (!vm.AllServersHidden || ((Forms.ToolStripMenuItem)window.BuildMenu().Items[2]).DropDownItems.Count != 0)
            throw new InvalidOperationException("Hidden subscriptions must be absent in the tray and distinct from an empty library.");
        vm.ToggleSubscriptionVisibility.Execute(hiddenSub);
        if (vm.ServerRows.Count == 0) throw new InvalidOperationException("Showing a subscription must restore its server rows.");
        vm.ServerSearch = "  vmess  ";
        if (vm.ServerRows.Count != 1 || vm.ServerRows[0].Left.Type != "vmess") throw new InvalidOperationException("Search by protocol must trim whitespace.");
        vm.FavoritesOnly = true;
        if (!vm.NoServerMatches) throw new InvalidOperationException("Empty favorites should show the reset action.");
        vm.FavoriteServer.Execute(vm.Data.Servers[1]);
        if (vm.NoServerMatches || vm.ServerRows.Count != 1) throw new InvalidOperationException("Favorite must appear immediately.");
        vm.FavoriteServer.Execute(vm.Data.Servers[1]); vm.ClearServerFilter.Execute(null);
        if (vm.HasServerFilter || vm.ServerRows.Count != (vm.Data.Servers.Count + 1) / 2) throw new InvalidOperationException("Reset must restore the unfiltered list.");
        vm.RuleSearch = "no-matching-rule-expected";
        if (!vm.NoRuleMatches) throw new InvalidOperationException("Rule search with no matches must offer reset.");
        vm.ClearRuleSearch.Execute(null);
        if (vm.NoRuleMatches || vm.VisibleRules.Count == 0) throw new InvalidOperationException("Rule reset must restore matches.");
        report.Add("Hidden subscriptions, tray filtering, protocol search, favorites and rule search reset passed.");
        var previousIds = vm.Data.Subscriptions.Select(s => s.Id).ToHashSet();
        Dialogs.RenderObserver = dialog => dialog.Dispatcher.BeginInvoke(new Action(() => {
            var fields = Descendants(dialog).OfType<TextBox>().ToArray();
            if (fields.Length != 5) throw new InvalidOperationException("TrustTunnel manual form must expose its five text fields.");
            fields[0].Text = "Manual TrustTunnel fixture"; fields[1].Text = "127.0.0.1:9"; fields[2].Text = "vpn.example.org"; fields[3].Text = ""; fields[4].Text = "fixture";
            Descendants(dialog).OfType<PasswordBox>().Single().Password = "fixture-secret";
            dialog.UpdateLayout(); Capture(dialog, "TrustTunnel-Manual");
            Descendants(dialog).OfType<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        try { vm.AddTrustTunnel.Execute(null); } finally { Dialogs.RenderObserver = null; }
        await vm.StopScansAsync();
        var manualSub = vm.Data.Subscriptions.Single(s => !previousIds.Contains(s.Id));
        var manualNode = vm.Data.Servers.Single(s => s.SubscriptionId == manualSub.Id);
        if (!manualNode.IsTrustTunnel || manualNode.Sni != "vpn.example.org" || manualNode.TrustTunnel?.Username != "fixture" || vm.SelectedServer != selectedBeforeHide) throw new InvalidOperationException("Manual TrustTunnel must keep TLS fields and existing selection.");
        vm.Data.Servers.Remove(manualNode); vm.Data.Subscriptions.Remove(manualSub); vm.RefreshServers();
        selectedBeforeHide!.MeasuredMode = LatencyMode.HttpsGet; selectedBeforeHide.LatencyMs = 271;
        if (selectedBeforeHide.LatencyQuality != LatencyQuality.Good) throw new InvalidOperationException("271 ms HTTPS GET must be green.");
        report.Add("Manual TrustTunnel form/import and password masking; subscription visibility preserves selection; HTTPS 271 ms stays green.");
        report.Add("Connection regressions: stable refreshed selection; coalesced rule edits; stable beyond 5 seconds; stale recovery ignored; manual off/cancel wins; edits during startup applied; traffic directions and units; XHTTP reaches helper.");
        vm.Go("Servers"); vm.LatencyIndex = 0; vm.LatencyIndex = 1; vm.LatencyIndex = 2; vm.LatencyIndex = 3; vm.LatencyIndex = 0; vm.CancelPing.Execute(null); vm.Go("Home");
        await Task.Delay(400);
        if (vm.Scanning) throw new InvalidOperationException("Rapid mode changes and navigation must cancel pending scans.");
        vm.LatencyIndex = 1;
        foreach (var (node, ms) in vm.Data.Servers.Zip(new long?[] { 25, 125, 310, 68, 91, 165, 240, null, 80 })) { node.LatencyMs = ms; node.Latency = ms is null ? "—" : ms + " ms"; }
        report.Add("Bundled flags, HTTPS GET default and four-method scan/navigation cancellation passed.");
        window.ShowWindow();
        foreach (var page in new[] { "Home", "Servers", "Rules", "Subscriptions", "Settings" })
        {
            vm.Go(page); await vm.StopScansAsync(); await Task.Delay(300); window.UpdateLayout();
            foreach (var (node, ms) in vm.Data.Servers.Zip(new long?[] { 25, 125, 310, 68, 91, 165, 240, null, 80 })) { node.LatencyMs = ms; node.Latency = ms is null ? "—" : ms + " ms"; }
            vm.RefreshServers(); await Task.Delay(50);
            window.UpdateLayout();
            CheckGeometry(window, page);
            if (page == "Servers" && Descendants(window).OfType<FlagView>().Count(flag => flag.IsVisible) != vm.Data.Servers.Count) throw new InvalidOperationException("Odd server lists must not render an empty card.");
            foreach (var scale in new[] { 1.0, 1.25, 1.5, 1.75 })
            {
                var bitmap = new RenderTargetBitmap((int)(window.ActualWidth * scale), (int)(window.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); bitmap.Render(window);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var output = File.Create(Path.Combine(Root, page + "-" + (int)(scale * 100) + ".png")); encoder.Save(output);
            }
            report.Add(page + " rendered at 100/125/150/175%.");
        }
        vm.Go("Home"); window.UpdateLayout();
        var home = Descendants(window).OfType<HomeView>().Single();
        var homeServers = (ServersView)home.FindName("HomeServers");
        var homeList = (ListBox)home.FindName("HomeScroll");
        if (!homeServers.Embedded || !homeServers.ToolbarOnly || homeList.Items.Count != vm.ServerRows.Count + 1)
            throw new InvalidOperationException("Home must contain one overview and all subscription server rows.");
        if (Descendants(home).OfType<ScrollViewer>().Count(v => v.IsVisible && v.ComputedVerticalScrollBarVisibility == Visibility.Visible) != 1) throw new InvalidOperationException("Home must have one shared scroll surface.");
        var scrollHome = Descendants(home).OfType<ScrollViewer>().First(); scrollHome.ScrollToBottom(); await Task.Delay(200); window.UpdateLayout();
        Capture(window, "Home-Servers");
        if (((Button)home.FindName("HomeVpnControl")).Command != vm.ToggleConnect ||
            ((Button)home.FindName("HomeBirdControl")).Command != vm.ChangeNetBird ||
            ((Button)home.FindName("HomeDirectControl")).Command != vm.CheckRoute)
            throw new InvalidOperationException("Home must expose the same actions as the Connections page.");
        await CheckScanViewportAsync(window, vm, home, homeServers, scrollHome, report);
        scrollHome.ScrollToTop(); await Task.Delay(100); window.UpdateLayout();
        var serverDock = (Button)home.FindName("OpenServersCard"); var modeDock = (Button)home.FindName("ModeCard");
        if (Math.Abs(serverDock.ActualHeight - modeDock.ActualHeight) > .1 || Math.Abs(serverDock.TranslatePoint(new(), home).Y - modeDock.TranslatePoint(new(), home).Y) > .1 || !ReferenceEquals(serverDock.Style, modeDock.Style)) throw new InvalidOperationException("Home server and routing surfaces must have identical height, alignment and hover style.");
        ((Button)home.FindName("OpenServersCard")).Command.Execute("Servers");
        if (vm.PageName != "Servers") throw new InvalidOperationException("Home server card must navigate.");
        await vm.StopScansAsync(); vm.Go("Home"); window.UpdateLayout(); home = Descendants(window).OfType<HomeView>().Single();
        RoutingRule? routeCheckDraft = null;
        Dialogs.RenderObserver = dialog => dialog.Dispatcher.BeginInvoke(new Action(() =>
        {
            var target = Descendants(dialog).OfType<Button>().Single(b => Equals(b.Tag, "EntirePC"));
            target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        try { ((Button)home.FindName("ModeCard")).Command.Execute(null); }
        finally { Dialogs.RenderObserver = null; }
        if (!vm.IsWholePc) throw new InvalidOperationException("Home mode card must change routing.");
        vm.IsWholePc = false;
        vm.LatencyIndex = 0; ((Button)home.FindName("HomePing")).Command.Execute(null);
        using (var pingTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(7)))
            while (vm.SelectedServer?.LatencyMs != -1) await Task.Delay(30, pingTimeout.Token);
        vm.LatencyIndex = 1;
        report.Add("Home: scrollable all-subscription server list and controls; server navigation; routing-mode dialog; clickable ping and red unavailable state.");
        await CheckHomeStatesAsync(window, vm, report);
        await CheckHomeVirtualizationAsync(window, vm, report);
        CheckNewestRules(vm, report);
        vm.Go("Settings"); await Task.Delay(200); window.UpdateLayout();
        var settings = Descendants(window).OfType<SettingsView>().Single();
        var settingsSearch = (TextBox)settings.FindName("SettingsSearch");
        settingsSearch.Text = "MTU"; window.UpdateLayout();
        if (Descendants(settings).OfType<SettingRow>().Count(r => r.Visibility == Visibility.Visible) != 1) throw new InvalidOperationException("Settings search must find MTU across categories.");
        settingsSearch.Text = "no-setting-has-this-name";
        if (Descendants(settings).OfType<SettingRow>().Any(r => r.Visibility == Visibility.Visible)) throw new InvalidOperationException("Settings empty search result is inconsistent.");
        settingsSearch.Clear();
        var settingsScroll = (ScrollViewer)settings.FindName("SettingsScroll");
        settingsScroll.ScrollToEnd(); window.UpdateLayout();
        if (settingsScroll.ScrollableHeight > 0 && settingsScroll.VerticalOffset <= 0) throw new InvalidOperationException("Settings scrolling must reach the lower rows.");
        settingsScroll.ScrollToTop(); window.UpdateLayout();
        foreach (var category in new[] { "Network", "Appearance", "Behavior", "Advanced", "Updates", "All" })
        {
            Descendants(settings).OfType<RadioButton>().Single(r => r.Tag as string == category).IsChecked = true;
            await Task.Delay(400); window.UpdateLayout(); Capture(window, "Settings-" + category);
            if (!Descendants(settings).OfType<CheckBox>().Any(Motion.GetSlidingSwitch)) throw new InvalidOperationException("Settings switch style must enable sliding motion.");
            foreach (var toggle in Descendants(settings).OfType<CheckBox>().Where(Motion.GetSlidingSwitch))
                if (toggle.Template.FindName("Thumb", toggle) is not FrameworkElement thumb || thumb.RenderTransform is not TranslateTransform slide || slide.X != (toggle.IsChecked == true ? 20 : 0)) throw new InvalidOperationException("Initial switch thumb must reflect its checked state.");
        }
        var originalAccent = vm.AccentColor;
        Descendants(settings).OfType<RadioButton>().Single(r => r.Tag as string == "Updates").IsChecked = true;
        // Before publication the bundled GitHub URL still points to the previous release.
        // Verify the exact signed candidate built beside this workspace instead.
        var candidateFeed = Path.GetFullPath(Path.Combine(Root, "..", "..", "dist", "update.json"));
        if (File.Exists(candidateFeed))
        {
            var savedSource = vm.Settings.UpdateSource; vm.Settings.UpdateSource = candidateFeed;
            await vm.CheckUpdatesAsync(false);
            vm.Settings.UpdateSource = savedSource;
            if (!vm.UpdateStatus.Contains(vm.AppVersion) || vm.UpdateVisibility != Visibility.Collapsed) throw new InvalidOperationException("Published signed feed must report the current build as up to date.");
        }
        await CheckUpdateOverlayAsync(window, vm, report);
        foreach (var accent in new[] { "Blue", "Emerald", "Violet", "Cyan" }) { vm.AccentColor = accent; if (Application.Current.Resources["Accent"] is not SolidColorBrush) throw new InvalidOperationException("Accent must apply to live resources."); }
        vm.AccentColor = originalAccent;
        vm.PureBlack = true; if (((SolidColorBrush)Application.Current.Resources["Background"]).Color != Colors.Black) throw new InvalidOperationException("OLED background was not applied."); vm.PureBlack = false;
        vm.AnimationsEnabled = false; vm.IsProxyMode = true; window.UpdateLayout();
        foreach (var toggle in Descendants(settings).OfType<CheckBox>().Where(Motion.GetSlidingSwitch)) if (Motion.GetSwitchOffset(toggle) != (toggle.IsChecked == true ? 20 : 0) || toggle.HasAnimatedProperties) throw new InvalidOperationException("Reduced motion switches must move immediately with no animation.");
        vm.IsTunMode = true; vm.AnimationsEnabled = true;
        await Task.Delay(250);
        foreach (var toggle in Descendants(settings).OfType<CheckBox>().Where(Motion.GetSlidingSwitch))
        {
            if (toggle.Template.FindName("Thumb", toggle) is not FrameworkElement thumb || thumb.RenderTransform is not TranslateTransform slide || slide.X != (toggle.IsChecked == true ? 20 : 0)) throw new InvalidOperationException("Switch thumb must reflect its actual checked state.");
        }
        report.Add("Live accent palettes, OLED and reduced-motion switch behavior passed.");
        var sidebar = (Border)window.FindName("SidebarHost");
        var toggleMenu = (Button)window.FindName("SidebarToggle");
        var arrow = (RotateTransform)window.FindName("SidebarRotation");
        var logo = (Image)window.FindName("BrandLogo");
        var navigation = ((StackPanel)window.FindName("NavigationItems")).Children.OfType<Button>().ToArray();
        Point Center(FrameworkElement element) => element.TranslatePoint(new(element.ActualWidth / 2, element.ActualHeight / 2), window);
        window.UpdateLayout();
        var logoPosition = Center(logo);
        var icons = navigation.Select(b => Descendants(b).OfType<IconView>().Single()).ToArray();
        var positions = icons.Select(Center).ToArray();
        void CheckSidebar(bool collapsed)
        {
            window.UpdateLayout();
            var hint = Application.Current.Resources[collapsed ? "ExpandSidebar" : "CollapseSidebar"];
            if (vm.SidebarCollapsed != collapsed || Math.Abs(sidebar.ActualWidth - (collapsed ? 76 : 200)) > .6 ||
                Math.Abs(arrow.Angle - (collapsed ? 0 : 180)) > 1 || !Equals(toggleMenu.ToolTip, hint) ||
                !Equals(System.Windows.Automation.AutomationProperties.GetName(toggleMenu), hint))
                throw new InvalidOperationException($"Sidebar action mismatch. Collapsed={collapsed}, width={sidebar.ActualWidth}, angle={arrow.Angle}");
            if ((Center(logo) - logoPosition).Length > 1 || Math.Abs(Center(toggleMenu).Y - Center(logo).Y) > 1 ||
                Math.Abs(Center(toggleMenu).X - sidebar.TranslatePoint(new(sidebar.ActualWidth, 0), window).X) > 1 ||
                icons.Where((icon, i) => (Center(icon) - positions[i]).Length > 1).Any())
                throw new InvalidOperationException("The sidebar toggle or navigation icons moved off their anchors.");
        }
        CheckSidebar(false);
        Capture(window, "Sidebar-Expanded");
        toggleMenu.Command.Execute(null);
        await Task.Delay(320);
        CheckSidebar(true);
        foreach (var name in new[] { "BrandLogo", "LogoHalo", "FooterBadge" })
        {
            var element = (FrameworkElement)window.FindName(name); var origin = element.TranslatePoint(new(), sidebar);
            if (origin.X < 0 || origin.X + element.ActualWidth > sidebar.ActualWidth || origin.Y < 0 || origin.Y + element.ActualHeight > sidebar.ActualHeight) throw new InvalidOperationException("Collapsed sidebar clips " + name);
        }
        Capture(window, "Sidebar-Collapsed");
        I18n.Set("English"); CheckSidebar(true);
        toggleMenu.Command.Execute(null); await Task.Delay(80);
        toggleMenu.Command.Execute(null); await Task.Delay(55);
        toggleMenu.Command.Execute(null); await Task.Delay(320);
        CheckSidebar(false);
        I18n.Set("Русский");
        vm.AnimationsEnabled = false;
        toggleMenu.Command.Execute(null); CheckSidebar(true);
        toggleMenu.Command.Execute(null); CheckSidebar(false);
        vm.AnimationsEnabled = true;
        report.Add("Sidebar direction, RU/EN action, rapid reversal, reduced motion and logo/menu alignment passed.");
        if (vm.ImportQuickSubscription.CanExecute(null)) throw new InvalidOperationException("Empty quick subscription must be disabled.");
        var originalSubscriptions = vm.Data.Subscriptions.Count; var originalServers = vm.Data.Servers.Count;
        vm.QuickSource = $"vless://{Guid.NewGuid()}@127.0.0.1:9?security=none&type=tcp#Quick-import-fixture";
        vm.ImportQuickSubscription.Execute(null);
        var importTimeout = Stopwatch.StartNew(); while (vm.Importing && importTimeout.Elapsed < TimeSpan.FromSeconds(5)) await Task.Delay(50);
        if (vm.Importing || vm.Data.Subscriptions.Count != originalSubscriptions + 1 || vm.Data.Servers.Count != originalServers + 1 || vm.QuickSource != "" || vm.PageName != "Servers") throw new InvalidOperationException("Quick import must add the subscription, clear the field and show servers.");
        vm.Go("Settings");
        report.Add("Animated sidebar final widths and inline subscription import passed.");
        vm.IsProxyMode = true; if (vm.IsTunMode || !vm.IsProxyMode) throw new InvalidOperationException("TUN and Proxy cannot be active together.");
        vm.IsTunMode = true; if (!vm.IsTunMode || vm.IsProxyMode) throw new InvalidOperationException("TUN must switch Proxy off.");
        report.Add("Settings categories, cross-category search, empty results and TUN/Proxy exclusivity passed.");
        window.Width = window.MinWidth; window.Height = window.MinHeight; window.UpdateLayout();
        foreach (var page in new[] { "Home", "Servers", "Rules", "Connections", "Protection", "Subscriptions", "Settings" }) { vm.Go(page); await vm.StopScansAsync(); await Task.Delay(150); window.UpdateLayout(); if (page == "Rules") CheckRulesViewport(window); Capture(window, page + "-Minimum"); }
        report.Add("Connections and Protection render at minimum window size.");
        window.Width = 1000; window.Height = 740; window.UpdateLayout();
        vm.Go("Settings"); await Task.Delay(150); I18n.Set("English"); window.UpdateLayout(); Capture(window, "Settings-English"); I18n.Set("Русский");
        string dialogName = "Subscription"; Exception? renderFailure = null;
        Dialogs.RenderObserver = dialog => dialog.Dispatcher.BeginInvoke(new Action(() =>
        {
            try {
                dialog.UpdateLayout();
                if (dialogName == "Rule")
                {
                    CheckRuleEditor(dialog, vm);
                    Descendants(dialog).OfType<Button>().Single(button => button.Content as string == I18n.T("Проверить маршрут", "Check route"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                if (window.Content is not UIElement { Effect: System.Windows.Media.Effects.BlurEffect { Radius: 8 } }) throw new InvalidOperationException("Modal background must be blurred.");
                Capture(dialog, "Dialog-" + dialogName); Capture(window, "Backdrop-" + dialogName);
            }
            catch (Exception error) { renderFailure = error; }
            finally { dialog.Close(); }
        }));
        try
        {
            Dialogs.Subscription(null); dialogName = "Rule"; Dialogs.Rule(null, vm.Data.Servers, draft => routeCheckDraft = draft);
            dialogName = "RouteCheck"; Dialogs.RouteCheck(vm, routeCheckDraft);
            dialogName = "Preset"; Dialogs.Preset(vm.Presets);
            dialogName = "Application"; await Dialogs.ApplicationAsync();
            dialogName = "Confirm"; Dialogs.Confirm("Удалить правило?", "UI test fixture");
            dialogName = "TrustTunnel"; Dialogs.TrustTunnelTransport("http3");
            var folderRule = new RoutingRule { Name = "Fixture folder rule", Values = ["folder.example"], UseVpn = true };
            vm.ActiveProfile.Rules.Add(folderRule); vm.RulesChanged();
            var fixtureFolder = vm.CreateFolder("Работа", "Violet", "Briefcase", [folderRule]);
            var directInFolder = new RoutingRule { Name = "Fixture direct in folder", Values = ["git.folder.example"], UseVpn = false, FolderId = fixtureFolder.Id };
            vm.InsertRule(directInFolder);
            vm.CreateFolder("Пустая папка", "Emerald", "Star");
            vm.Go("Rules"); await Task.Delay(250); window.UpdateLayout(); Capture(window, "Rules-Folders");
            vm.RemoveFolder(vm.ActiveProfile.Folders.Single(f => f.Name == "Пустая папка"), deleteRules: false);
            vm.ActiveProfile.Rules.Remove(directInFolder); vm.RulesChanged();
            dialogName = "GeoSet"; Dialogs.GeoSet(RuleKind.GeoSite);
            dialogName = "FolderEditor"; Dialogs.FolderEditor(fixtureFolder, vm.ActiveProfile.Rules.ToList());
            dialogName = "FolderNew"; Dialogs.FolderEditor(null, vm.ActiveProfile.Rules.ToList(), RuleFolders.ToLink(fixtureFolder, [folderRule]));
            dialogName = "FolderShare"; Dialogs.FolderShare(fixtureFolder, [folderRule]);
            dialogName = "FolderDelete"; Dialogs.DeleteFolderChoice(fixtureFolder.Name, 1);
            vm.SetRecentDomainsForTest([new("git.hai.example", 443, "chrome.exe", "NetBird", DateTimeOffset.UtcNow, 2), new("www.youtube.com", 443, "chrome.exe", "VPN", DateTimeOffset.UtcNow, 5)]);
            dialogName = "PickFromRules"; Dialogs.PickFromRules(vm.ActiveProfile.Rules, vm.ActiveProfile.Folders, keywords: true);
            dialogName = "AddressList"; Dialogs.AddressList("Защита выбранных адресов", "Домены и IP/CIDR", ["chatgpt.com", "203.0.113.0/24"], lines => DestinationGuard.Parse(lines).Entries, () => null);
            typeof(MainViewModel).GetProperty(nameof(vm.ZapretState))!.SetValue(vm, new ZapretStatus(true, true, "general (EXP).bat", null,
                ["general.bat", "general (EXP).bat"], ["Zapret 2", "Zapret 2"], DateTimeOffset.UtcNow, true));
            vm.Settings.ZapretProfile = "general (EXP).bat";
            vm.Settings.ObhodFolder = @"D:\ZAPRET2";
            dialogName = "Zapret"; Dialogs.ZapretSettings(vm);
            dialogName = "DirectPolicy"; Dialogs.DirectPolicyEditor(new() { Include = ["example.org"] }, "");
            vm.SetRecentDomainsForTest([]);
            vm.ActiveProfile.Rules.Remove(folderRule); vm.ActiveProfile.Folders.Remove(fixtureFolder); vm.RulesChanged();
        }
        finally { Dialogs.RenderObserver = null; }
        if (renderFailure is not null) throw renderFailure;
        CheckMergeIntoGroup(vm);
        if (routeCheckDraft is not { Kind: RuleKind.Application, Target: RouteTarget.Vpn })
            throw new InvalidOperationException("Route check must receive the unsaved editor rule.");
        if (((UIElement)window.Content).Effect is not null || Dialogs.ModalOpen) throw new InvalidOperationException("Closing dialogs must restore the background.");
        report.Add("Rule editor: all six types, optional name, actions and server references; full button areas; modal blur/restoration passed.");
        report.Add("Native dialogs rendered with the shared theme, including the Zapret 2 profile picker and TrustTunnel transport selection.");
        var originalProfile = vm.ActiveProfile;
        var adminProfile = new Profile { Name = "Правила админа · UI fixture" }; vm.Data.Profiles.Add(adminProfile); vm.ActiveProfile = adminProfile;
        Dialogs.RenderObserver = dialog => dialog.Dispatcher.BeginInvoke(new Action(() => Descendants(dialog).OfType<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent))));
        try { vm.AddPreset.Execute(null); vm.AddPreset.Execute(null); }
        finally { Dialogs.RenderObserver = null; }
        if (adminProfile.Rules.Count != 42 || adminProfile.Rules.Count(r => !r.UseVpn) != 6) throw new InvalidOperationException("Admin preset command must add 42 rules exactly once.");
        vm.Go("Rules"); await Task.Delay(250); window.UpdateLayout(); Capture(window, "Rules-Admin");
        window.Width = window.MinWidth; window.Height = window.MinHeight; window.UpdateLayout(); Capture(window, "Rules-Admin-Minimum"); CheckRulesViewport(window);
        window.Width = 1000; window.Height = 740; window.UpdateLayout();
        var firstRule = adminProfile.Rules[0];
        Dialogs.RenderObserver = dialog => dialog.Dispatcher.BeginInvoke(new Action(() => {
            var editor = Descendants(dialog).OfType<RuleEditor>().Single(); editor.NameField.Text = "Edited fixture";
            Descendants(dialog).OfType<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        try { vm.EditRule.Execute(firstRule); } finally { Dialogs.RenderObserver = null; }
        if (adminProfile.Rules[0].Id != firstRule.Id || adminProfile.Rules[0].Name != "Edited fixture" || adminProfile.Rules[0].UseVpn) throw new InvalidOperationException("Saving an edit must preserve the rule ID and Direct action.");
        vm.ActiveProfile = originalProfile; vm.Data.Profiles.Remove(adminProfile);
        report.Add("Admin preset Add command applied twice without duplicates (42 rules / 6 Direct); modal Save edited the same ID and kept its action.");
        vm.Go("Rules"); for (var i = 0; i < 500; i++) vm.ActiveProfile.Rules.Add(new() { Name = "Rule " + i, Values = [$"site{i}.example.com"] }); vm.RuleSearch = ""; vm.RuleSearch = "Rule"; await Task.Delay(200); window.UpdateLayout();
        vm.IsWholePc = true; window.UpdateLayout(); if (Descendants(window).OfType<RadioButton>().Count(r => r.IsChecked == true) != 1) throw new InvalidOperationException("Routing mode selection is inconsistent.");
        vm.IsWholePc = false; window.UpdateLayout(); if (Descendants(window).OfType<RadioButton>().Count(r => r.IsChecked == true) != 1) throw new InvalidOperationException("Selective mode selection is inconsistent.");
        report.Add("Mode switches: one selection in Entire PC and By rules.");
        var boxes = Descendants(window).OfType<ListBox>().ToArray(); var realized = boxes.Sum(b => Descendants(b).OfType<ListBoxItem>().Count()); report.Add($"503 rules, realized list containers: {realized} (virtualization).");
        vm.Go("Home"); await Task.Delay(1000); using var process = Process.GetCurrentProcess(); process.Refresh(); var before = process.TotalProcessorTime; await Task.Delay(3000); process.Refresh(); report.Add($"After rendering (not an idle benchmark): Working Set {process.WorkingSet64 / 1048576.0:F1} MB; private {process.PrivateMemorySize64 / 1048576.0:F1} MB; 3-second CPU {(process.TotalProcessorTime - before).TotalMilliseconds / 3000 / Environment.ProcessorCount * 100:F3}%.");
        File.WriteAllLines(Path.Combine(Root, "report.txt"), report);
    }
    internal static async Task MeasureIdleAsync(MainWindow window)
    {
        await Task.Delay(2000);
        var process = Process.GetCurrentProcess(); process.Refresh();
        var cpu = process.TotalProcessorTime; var timer = Stopwatch.StartNew();
        await Task.Delay(5000); process.Refresh();
        var visibleCpu = (process.TotalProcessorTime - cpu).TotalMilliseconds / timer.Elapsed.TotalMilliseconds / Environment.ProcessorCount * 100;
        var workingSet = process.WorkingSet64 / 1048576d; var privateBytes = process.PrivateMemorySize64 / 1048576d;
        window.Hide(); await Task.Delay(1000); cpu = process.TotalProcessorTime; timer.Restart();
        await Task.Delay(5000); process.Refresh();
        var hiddenCpu = (process.TotalProcessorTime - cpu).TotalMilliseconds / timer.Elapsed.TotalMilliseconds / Environment.ProcessorCount * 100;
        File.WriteAllText(Path.Combine(Root, "idle-report.txt"), $"Disconnected synthetic fixture, no screen captures or explicit GC. Visible CPU {visibleCpu:F3}%; hidden CPU {hiddenCpu:F3}%; visible Working Set {workingSet:F1} MB, private {privateBytes:F1} MB.\n");
    }
    private static void CheckTrayMenu(MainWindow window, MainViewModel vm, List<string> report)
    {
        var menu = window.BuildMenu();
        var serverItems = ((Forms.ToolStripMenuItem)menu.Items[2]).DropDownItems;
        serverItems[1].PerformClick();
        if (vm.SelectedServer != vm.Data.Servers[1]) throw new InvalidOperationException("Tray server selection did not update the view model.");
        for (var i = 0; i < 100; i++)
        {
            var previous = menu.Items.Cast<Forms.ToolStripItem>().SelectMany(item => item is Forms.ToolStripMenuItem submenu
                ? submenu.DropDownItems.Cast<Forms.ToolStripItem>().Append(item) : [item]).ToArray();
            menu = window.BuildMenu();
            if (previous.Any(item => !item.IsDisposed)) throw new InvalidOperationException("Rebuilding the tray menu did not dispose: " + string.Join(", ", previous.Where(item => !item.IsDisposed).Select(item => item.GetType().Name + ": " + item.Text)));
            if (menu.Items.Count != 7 || menu.Items[0].Text != vm.ConnectLabel) throw new InvalidOperationException("Repeated tray rebuilds changed the menu contents.");
            var servers = ((Forms.ToolStripMenuItem)menu.Items[2]).DropDownItems.Cast<Forms.ToolStripMenuItem>().ToArray();
            if (servers.Length != vm.Data.Servers.Count || servers.Count(item => item.Checked) != 1 || !servers[1].Checked)
                throw new InvalidOperationException("The tray menu must retain the current server selection.");
            var profiles = ((Forms.ToolStripMenuItem)menu.Items[3]).DropDownItems.Cast<Forms.ToolStripMenuItem>().ToArray();
            if (profiles.Length != vm.Data.Profiles.Count || profiles.Count(item => item.Checked) != 1)
                throw new InvalidOperationException("The tray menu must retain the current profile selection.");
        }
        vm.SelectedServer = vm.Data.Servers[0];
        report.Add("Tray menu rebuilt 100 times; old items/submenus disposed; server selection and profile checks passed.");
    }
    private static async Task CheckCaptionButtonsAsync(MainWindow window, MainViewModel vm, List<string> report)
    {
        var minimize = (Button)window.FindName("MinimizeButton");
        var maximize = (Button)window.FindName("MaximizeButton");
        var close = (Button)window.FindName("CloseButton");
        foreach (var button in new[] { minimize, maximize, close })
            if (button.ActualWidth < 46 || button.ActualHeight < 36) throw new InvalidOperationException("Caption buttons must have a full 46×36 hit area.");
        minimize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (window.WindowState != WindowState.Minimized) throw new InvalidOperationException("Minimize button failed.");
        window.WindowState = WindowState.Normal;
        maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (window.WindowState != WindowState.Maximized || ((IconView)maximize.Content).Icon != "Restore" || maximize.ToolTip as string != "Восстановить")
            throw new InvalidOperationException("Maximize button must switch to Restore.");
        Capture(window, "Window-Maximized");
        I18n.Set("English");
        if (maximize.ToolTip as string != "Restore" || close.ToolTip as string != "Close") throw new InvalidOperationException("Caption labels must follow the selected language.");
        I18n.Set("Русский");
        maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (window.WindowState != WindowState.Normal || ((IconView)maximize.Content).Icon != "Maximize" || maximize.ToolTip as string != "Развернуть")
            throw new InvalidOperationException("Restore button failed.");
        var minimizeToTray = vm.Settings.MinimizeToTray;
        vm.Settings.MinimizeToTray = true;
        close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (window.IsVisible) throw new InvalidOperationException("Close must respect Minimize to tray.");
        window.Show();
        vm.Settings.MinimizeToTray = minimizeToTray;
        report.Add("Caption buttons: hit areas, minimize, maximize/restore icon and labels, language and close-to-tray behavior passed.");
    }
    private static async Task CheckWindowRestorationAsync(MainWindow window, MainViewModel vm, List<string> report)
    {
        var originalMotion = vm.AnimationsEnabled; var originalBlack = vm.PureBlack;
        var surface = (Grid)window.FindName("WindowSurface");
        var width = window.Width; var height = window.Height;
        var paths = new[] { "Hide", "Minimize", "Close", "Maximized" };
        var closeToTray = vm.Settings.MinimizeToTray; vm.Settings.MinimizeToTray = true;
        try
        {
            foreach (var motion in new[] { false, true })
            foreach (var black in new[] { false, true })
            foreach (var path in paths)
            {
                vm.AnimationsEnabled = motion; vm.PureBlack = black;
                if (path == "Minimize") window.WindowState = WindowState.Minimized;
                else if (path == "Close") ((Button)window.FindName("CloseButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else { if (path == "Maximized") window.WindowState = WindowState.Maximized; window.Hide(); }
                // Exercise the actual tray Open command, not Window.Show directly.
                window.BuildMenu().Items[5].PerformClick();
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle); window.UpdateLayout();
                if (!window.IsVisible || window.WindowState == WindowState.Minimized || window.AllowsTransparency || window.Opacity != 1 || surface.Opacity != 1)
                    throw new InvalidOperationException("Tray restore must present an opaque visible window.");
                if (path == "Maximized" && window.WindowState != WindowState.Maximized) throw new InvalidOperationException("Tray restore lost the maximized state.");
                if (window.Background is not SolidColorBrush background || background.Color.A != 255 || surface.Background is not SolidColorBrush fill || fill.Color != background.Color)
                    throw new InvalidOperationException("The window and root surface must have the same solid opaque theme background.");
                var bitmap = new RenderTargetBitmap((int)surface.ActualWidth, (int)surface.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(surface);
                var stride = bitmap.PixelWidth * 4; var pixels = new byte[stride * bitmap.PixelHeight]; bitmap.CopyPixels(pixels, stride, 0);
                for (var y = 12; y < bitmap.PixelHeight - 12; y += 24)
                    for (var x = 12; x < bitmap.PixelWidth - 12; x += 24)
                        if (pixels[y * stride + x * 4 + 3] != 255) throw new InvalidOperationException("Restored window has transparent client-area pixels.");
                if (System.Windows.Media.RenderOptions.ProcessRenderMode != System.Windows.Interop.RenderMode.SoftwareOnly)
                    throw new InvalidOperationException("Compatible rendering must be selected before any window is created.");
                window.WindowState = WindowState.Normal;
            }
            Capture(window, "Window-Restored");
            report.Add("Window restore: 16 actual tray Open cycles after Hide, Minimize, Close and Maximized; opaque pixel coverage, OLED/reduced motion and maximized state passed. Software rendering enabled for all WPF windows.");
        }
        finally { vm.Settings.MinimizeToTray = closeToTray; vm.AnimationsEnabled = originalMotion; vm.PureBlack = originalBlack; window.WindowState = WindowState.Normal; window.Width = width; window.Height = height; }
    }
    private static async Task CheckUpdateOverlayAsync(MainWindow window, MainViewModel vm, List<string> report)
    {
        var version = Version.Parse(vm.AppVersion);
        var next = new Version(version.Major, version.Minor, version.Build + 1).ToString();
        var candidate = new AvailableUpdate(new(next, "fixture.exe", 90 * 1048576, new string('0', 64), "Более плавная работа приложения и улучшения подключения.\nНастройки, подписки и правила будут сохранены."), "fixture.exe");
        window.Hide(); vm.SetAvailableUpdate(candidate);
        if (vm.UpdateOverlayOpen) throw new InvalidOperationException("Updates must not open a window while the app is in the tray.");
        window.ShowWindow();
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        window.TryShowUpdate();
        await Task.Delay(350); window.UpdateLayout();
        var overlay = (UpdateOverlay)window.FindName("UpdatePopup");
        var surface = (Grid)window.FindName("AppSurface");
        if (!vm.UpdateOverlayOpen || !overlay.IsVisible || surface.IsEnabled || surface.Effect is not System.Windows.Media.Effects.BlurEffect)
            throw new InvalidOperationException($"The foreground update offer must be modal with a blurred, disabled background. Active={window.IsActive}, state={window.WindowState}, modal={Dialogs.ModalOpen}, canPrompt={vm.CanPromptForUpdate}, visible={window.IsVisible}, open={vm.UpdateOverlayOpen}, overlay={overlay.IsVisible}, enabled={surface.IsEnabled}, effect={surface.Effect?.GetType().Name ?? "none"}.");
        Capture(window, "Update-Available");
        var oldWidth = window.Width; var oldHeight = window.Height; window.Width = 860; window.Height = 660; window.UpdateLayout();
        foreach (var name in new[] { "LaterButton", "UpdateButton" })
        {
            var button = (Button)overlay.FindName(name);
            var bounds = button.TransformToAncestor(window).TransformBounds(new Rect(0, 0, button.ActualWidth, button.ActualHeight));
            if (button.ActualHeight < 46 || button.ActualWidth < 200 || bounds.Bottom > window.ActualHeight)
                throw new InvalidOperationException("Update popup actions must fit at minimum window size.");
        }
        Capture(window, "Update-Minimum");
        vm.DeferUpdate.Execute(null); window.UpdateLayout();
        if (vm.UpdateOverlayOpen || !surface.IsEnabled || surface.Effect is not null) throw new InvalidOperationException("Not now must restore the underlying application.");
        vm.SetAvailableUpdate(candidate); window.TryShowUpdate();
        if (vm.UpdateOverlayOpen) throw new InvalidOperationException("The same release must not prompt again in this session.");
        vm.InstallUpdate.Execute(null);
        if (!vm.UpdateOverlayOpen) throw new InvalidOperationException("Settings must be able to reopen a deferred update.");
        // Render-only fixtures set private presentation state; no download or installer is executed.
        static void Set(MainViewModel target, string name, object value) => typeof(MainViewModel).GetProperty(name)!.SetValue(target, value);
        Set(vm, nameof(vm.UpdateBusy), true); Set(vm, nameof(vm.UpdateStage), "Downloading"); Set(vm, nameof(vm.UpdatePercent), 57);
        Set(vm, nameof(vm.UpdateStatus), "Загружаем обновление…");
        await Task.Delay(350); window.UpdateLayout(); Capture(window, "Update-Progress");
        var progress = (ProgressBar)overlay.FindName("DownloadProgress");
        var rotation = (RotateTransform)overlay.FindName("SpinnerRotation");
        if (Math.Abs(progress.Value - 57) > .1 || (Motion.Enabled && !rotation.HasAnimatedProperties)) throw new InvalidOperationException("Download must show live progress and animated loading.");
        vm.AnimationsEnabled = false;
        if (rotation.HasAnimatedProperties || progress.HasAnimatedProperties) throw new InvalidOperationException("Update loading must respect reduced motion.");
        vm.AnimationsEnabled = true; window.Hide();
        if (rotation.HasAnimatedProperties) throw new InvalidOperationException("Hidden update loading must stop animating.");
        window.ShowWindow();
        Set(vm, nameof(vm.UpdatePercent), 100); Set(vm, nameof(vm.UpdateStage), "Verifying");
        Set(vm, nameof(vm.UpdateStatus), "Проверяем размер и SHA-256…");
        await Task.Delay(300); window.UpdateLayout(); Capture(window, "Update-Verify");
        Set(vm, nameof(vm.UpdateStage), "Restarting"); Set(vm, nameof(vm.UpdateStatus), "Ожидаем подтверждения Windows…");
        window.UpdateLayout(); Capture(window, "Update-Restart");
        Set(vm, nameof(vm.UpdateStage), "Failed"); Set(vm, nameof(vm.UpdateBusy), false);
        Set(vm, nameof(vm.UpdateStatus), "Запрос Windows отменён. Можно повторить обновление.");
        window.UpdateLayout(); Capture(window, "Update-Cancelled");
        if (!vm.AcceptUpdate.CanExecute(null) || !vm.UpdateOverlayOpen) throw new InvalidOperationException("Failed updates must offer retry without closing the app.");
        vm.DeferUpdate.Execute(null); vm.SetAvailableUpdate(candidate with { Release = candidate.Release with { Version = "99.0.0" } }); window.TryShowUpdate();
        if (!vm.UpdateOverlayOpen) throw new InvalidOperationException("A different new release must be eligible for a prompt.");
        vm.DeferUpdate.Execute(null); vm.SetAvailableUpdate(null);
        window.Width = oldWidth; window.Height = oldHeight; window.UpdateLayout();
        report.Add("Updates: tray deferral, automatic foreground offer, Not now/session suppression, explicit reopen, new release, modal blur, 46px actions at minimum size, progress/stages, reduced motion, hidden animation stop and retry UI. No installer launched.");
    }
    private static async Task CheckHomeStatesAsync(MainWindow window, MainViewModel vm, List<string> report)
    {
        // Earlier tray fixtures may leave a hidden-launch window minimized.
        // Visible animation assertions require a restored foreground surface.
        window.WindowState = WindowState.Normal; window.Show(); window.Activate();
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        // Presentation fixtures use actual traffic snapshots without starting a tunnel.
        static void Set(MainViewModel target, string name, object value) => typeof(MainViewModel).GetProperty(name)!.SetValue(target, value);
        static void Traffic(MainViewModel target, TrafficSnapshot? value) => typeof(MainViewModel).GetMethod("SetTraffic", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(target, [value]);
        vm.Go("Home"); await vm.StopScansAsync(); window.UpdateLayout();
        foreach (var (node, ms) in vm.Data.Servers.Zip(new long?[] { 25, 125, 310, 68, 91, 165, 240, null, 80 })) { node.LatencyMs = ms; node.Latency = ms is null ? "—" : ms + " ms"; }
        var home = Descendants(window).OfType<HomeView>().Single();
        var orbit = (RotateTransform)home.FindName("Orbit"); var runner = (SnowRunner)home.FindName("HeroMascot");
        var vpn = (Button)home.FindName("HomeVpnControl");
        var indicator = (Control)home.FindName("HomeVpnControlSwitch");
        var bird = (Control)home.FindName("HomeBirdControlSwitch");
        var wash = (Border)vpn.Template.FindName("HoverWash", vpn);
        if (runner.IsRunning || Motion.GetSwitchOffset(indicator) != 0 || !Motion.GetSwitchOn(bird))
            throw new InvalidOperationException("NetBird alone must not trigger the runner.");
        var startPoint = indicator.TranslatePoint(default, home);
        Motion.SetHighlight(wash, .095);
        await Task.Delay(65);
        var intermediate = wash.Opacity;
        Motion.SetHighlight(wash, 0);
        if (Math.Abs(wash.Opacity - intermediate) > .02) throw new InvalidOperationException("A hover reversal must retain the current opacity.");
        await Task.Delay(230);
        if (wash.Opacity != 0 || indicator.TranslatePoint(default, home) != startPoint || !vpn.RenderTransform.Value.IsIdentity)
            throw new InvalidOperationException("The switch panel moved during a hover.");
        wash.ClearValue(Motion.HighlightProperty);
        Set(vm, nameof(vm.State), ConnectionState.Connecting);
        await Task.Delay(180);
        if (runner.IsRunning) throw new InvalidOperationException("Connection pending must not animate the mascot.");
        window.UpdateLayout(); Capture(window, "Home-Connecting");
        if (Motion.Enabled && !orbit.HasAnimatedProperties) throw new InvalidOperationException($"Connecting must show a moving progress indicator: loaded={home.IsLoaded}, visible={home.IsVisible}, window={window.WindowState}, modal={Dialogs.ModalOpen}, overlay={vm.UpdateOverlayOpen}, busy={vm.ConnectionBusy}, context={home.DataContext?.GetType().Name}, subscribed={typeof(HomeView).GetField("vm", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(home) is MainViewModel}.");
        Set(vm, nameof(vm.State), ConnectionState.Connected); Set(vm, nameof(vm.VpnIp), "203.0.113.42"); Set(vm, nameof(vm.Session), "00:16:42");
        TrafficSnapshot? sample = null;
        var start = DateTimeOffset.UtcNow.AddSeconds(-150);
        for (var i = 0; i < 150; i++)
        {
            sample = new((1.8 + Math.Cos(i * .45) * .6) * 125_000, (24 + Math.Sin(i * .35) * 8) * 125_000, 27_000_000, 410_000_000, start.AddSeconds(i));
            Traffic(vm, sample);
        }
        Traffic(vm, sample);
        if (vm.DownloadHistory.Count != 120 || vm.UploadHistory.Count != 120) throw new InvalidOperationException("Traffic histories must retain only 120 samples and ignore a repeated timestamp.");
        await Task.Delay(200); window.UpdateLayout();
        foreach (var chart in Descendants(home).OfType<TrafficChart>())
            if (chart.Samples?.Count != 120 || chart.ActualWidth <= 0 || chart.ActualHeight <= 0) throw new InvalidOperationException("Traffic charts must display their measured direction.");
        if (Motion.Enabled)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            while (!runner.IsRunning) await Task.Delay(20, timeout.Token);
            var firstPose = runner.CurrentPose;
            // Rendering can start a few compositor ticks after a cold atlas load.
            var elapsed = Stopwatch.StartNew();
            while (runner.IsRunning && firstPose == runner.CurrentPose && elapsed.ElapsedMilliseconds < 2500)
                await Task.Delay(35);
            if (!runner.IsRunning || firstPose == runner.CurrentPose || orbit.HasAnimatedProperties)
                throw new InvalidOperationException($"Runner must advance after connection. Active={runner.IsRunning}, visible={runner.IsVisible}, state={window.WindowState}, spinner={orbit.HasAnimatedProperties}, changed={firstPose != runner.CurrentPose}.");
            await Task.Delay(65);
        }
        if (Motion.GetSwitchOffset(indicator) != 20 || indicator.TranslatePoint(default, home) != startPoint)
            throw new InvalidOperationException("The VPN switch must turn on without moving the panel.");
        Capture(window, "Home-Connected");
        var oldWidth = window.Width; var oldHeight = window.Height;
        window.Width = window.MinWidth; window.Height = window.MinHeight; window.UpdateLayout(); Capture(window, "Home-Connected-Minimum");
        var label = Descendants(vpn).OfType<TextBlock>().Single(t => t.Text == "Bebekon VPN");
        var measure = new TextBlock { Text = label.Text, FontFamily = label.FontFamily, FontWeight = label.FontWeight, FontSize = label.FontSize };
        measure.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (label.ActualWidth + 1 < measure.DesiredSize.Width) throw new InvalidOperationException("VPN label clipped in compact dashboard.");
        var connect = (Button)home.FindName("ConnectPower");
        if (connect.ActualWidth < 148 || Math.Abs(connect.ActualWidth - connect.ActualHeight) > .1) throw new InvalidOperationException("The primary action must remain a large circle at minimum size.");
        I18n.Set("English"); window.UpdateLayout(); Capture(window, "Home-English-Minimum"); I18n.Set("Русский");
        window.Width = oldWidth; window.Height = oldHeight;
        vm.AnimationsEnabled = false;
        if (runner.IsRunning || orbit.HasAnimatedProperties) throw new InvalidOperationException("Home motion must respect reduced motion.");
        vm.AnimationsEnabled = true; window.Hide();
        if (runner.IsRunning || orbit.HasAnimatedProperties) throw new InvalidOperationException("Home motion must stop while hidden.");
        window.Show(); window.Activate(); await Task.Delay(100);
        Set(vm, nameof(vm.State), ConnectionState.Disconnecting);
        if (runner.IsRunning) throw new InvalidOperationException("The runner must stop at disconnect.");
        Set(vm, nameof(vm.State), ConnectionState.Connected);
        await Task.Delay(60);
        Set(vm, nameof(vm.State), ConnectionState.Error);
        if (runner.IsRunning) throw new InvalidOperationException("A failed tunnel must stop the runner.");
        await Task.Delay(240);
        if (Motion.GetSwitchOffset(indicator) != 0) throw new InvalidOperationException("Rapid changes left the VPN switch on.");
        Traffic(vm, null); Set(vm, nameof(vm.VpnIp), "—"); Set(vm, nameof(vm.Session), "—");
        window.UpdateLayout(); Capture(window, "Home-Error");
        Set(vm, nameof(vm.State), ConnectionState.Disconnected);
        if (vm.DownloadHistory.Count != 0 || vm.UploadHistory.Count != 0 || orbit.HasAnimatedProperties) throw new InvalidOperationException("Disconnected home must clear session traffic and stop motion.");
        report.Add("VPN-only runner, independent NetBird control, rapid switch reversal and stable hover geometry passed.");
        report.Add("Night Track: theme migration, connecting/connected/error and English/minimum layouts, real traffic charts, runner advances and stops for reduced motion and hidden windows.");
    }
    private static void Capture(Window window, string name)
    {
        foreach (var scale in new[] { 1.0, 1.75 })
        {
            var bitmap = new RenderTargetBitmap((int)(window.ActualWidth * scale), (int)(window.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); bitmap.Render(window);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.Combine(Root, name + "-" + (int)(scale * 100) + ".png")); encoder.Save(output);
        }
    }
    private static void CheckGeometry(MainWindow window, string page)
    {
        var halo = (FrameworkElement)window.FindName("LogoHalo");
        if (!halo.IsVisible || halo.ActualWidth < 68 || halo.ActualHeight < 68) throw new InvalidOperationException("Logo glow is missing.");
        if (page == "Home")
        {
            var view = Descendants(window).OfType<HomeView>().Single(); var power = (FrameworkElement)view.FindName("PowerHalo"); var hero = (FrameworkElement)view.FindName("Hero");
            var bounds = power.TransformToAncestor(hero).TransformBounds(new Rect(0, 0, power.ActualWidth, power.ActualHeight));
            if (bounds.Top < 0 || bounds.Bottom > hero.ActualHeight) throw new InvalidOperationException("Home glow must fit inside its hero block.");
        }
        if (page == "Servers")
        {
            var values = Descendants(window).OfType<TextBlock>().Where(t => t.IsVisible && t.DataContext is Server && t.Text.EndsWith(" ms")).DistinctBy(t => ((Server)t.DataContext).Id).ToArray();
            if (values.Length != 8) { Capture(window, "Servers-Geometry-Failure"); throw new InvalidOperationException($"Latency fixtures must actually be rendered: {values.Length} values."); }
            foreach (var value in values)
            {
                var server = (Server)value.DataContext; var key = server.LatencyQuality switch { LatencyQuality.Good => "PingGood", LatencyQuality.Moderate => "PingModerate", _ => "PingPoor" };
                if (value.Foreground != Application.Current.Resources[key]) throw new InvalidOperationException("Measured latency must use its quality color.");
                var parent = VisualTreeHelper.GetParent(value);
                while (parent is not null && parent is not Button) parent = VisualTreeHelper.GetParent(parent);
                if (parent is Button ping)
                {
                    ping.IsEnabled = false; ping.ApplyTemplate();
                    if (ping.Template.FindName("HitArea", ping) is not Border surface || surface.Opacity != 1 || ping.Opacity != 1 || value.Opacity != 1)
                        throw new InvalidOperationException("Busy ping buttons must preserve full color intensity.");
                    ping.ClearValue(UIElement.IsEnabledProperty);
                }
            }
            foreach (var button in Descendants(window).OfType<Button>().Where(b => b.IsVisible && b.Style == Application.Current.Resources["IconButton"]))
                if (Math.Abs(button.ActualWidth - button.ActualHeight) > .1 || button.ActualWidth < 46) throw new InvalidOperationException("Server toolbar icons must have square 46×46 areas.");
        }
    }
    private static void CheckRulesViewport(MainWindow window)
    {
        var view = Descendants(window).OfType<RulesView>().Single();
        var list = (ListBox)view.FindName("RulesList");
        if (list.ActualHeight < 100) throw new InvalidOperationException($"Routing controls must leave a usable rules viewport at minimum window size, including with a banner: {list.ActualHeight:F1}px.");
    }
    private static async Task CheckRefreshOrderAsync(List<string> report)
    {
        var store = new StateStore(Path.Combine(Root, "refresh-regression"));
        store.Save(new AppState { Subscriptions = [new() { Name = "First", Source = "A" }] });
        using var vm = new MainViewModel(store);
        var sub = vm.Data.Subscriptions.Single();
        var pending = new TaskCompletionSource<(List<Server>, ProviderInfo)>();
        var old = vm.RefreshSubAsync(sub, load: (_, _) => pending.Task);
        var edit = new Subscription { Name = "Second", Source = "B" };
        await vm.RefreshSubAsync(sub, edit, (_, _) => Task.FromResult((new List<Server> { new() { Name = "Current" } }, new ProviderInfo { Total = 200 })));
        pending.SetResult(([new() { Name = "Stale" }], new() { Total = 100 }));
        if (await old || sub.Source != "B" || sub.Total != 200 || vm.Data.Servers.Single().Name != "Current")
            throw new InvalidOperationException("A provider reply overtook the user's edit.");
        pending = new();
        old = vm.RefreshSubAsync(sub, load: (_, _) => pending.Task);
        vm.Data.Subscriptions.Remove(sub); vm.Data.Servers.Clear();
        pending.SetResult(([new() { Name = "Deleted" }], new()));
        if (await old || vm.Data.Servers.Count != 0) throw new InvalidOperationException("A deleted subscription reappeared.");
        if (MainViewModel.FormatSession(TimeSpan.FromHours(49)) != "49:00:00" || MainViewModel.FormatSession(TimeSpan.FromSeconds(-1)) != "00:00:00")
            throw new InvalidOperationException("Session time must survive midnight and clock changes.");
        report.Add("Stale subscription edits, deletion and long session timing passed.");
    }
    private static async Task CheckStaleLatencyAsync(List<string> report)
    {
        var store = new StateStore(Path.Combine(Root, "latency-regression"));
        var data = new AppState(); var node = new Server { Name = "Probe fixture", Host = "127.0.0.1", Port = 9 }; data.Servers.Add(node); data.SelectedServerId = node.Id; store.Save(data);
        var pending = new TaskCompletionSource<LatencyResult>();
        using var vm = new MainViewModel(store, new ServiceClient(), null, (_, _, _, _, started) => { started?.Invoke(); return pending.Task; });
        vm.PingServer.Execute(null); vm.LatencyIndex = 2; vm.LatencyIndex = 1;
        pending.SetResult(new(73, LatencyMode.HttpsGet, DateTimeOffset.UtcNow));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (!vm.PingServer.CanExecute(null)) await Task.Delay(10, deadline.Token);
        if (vm.SelectedServer!.LatencyMs is not null) throw new InvalidOperationException("A GET → HEAD → GET change must reject the old GET result.");
        pending = new(); var prior = vm.SelectedServer;
        vm.PingServer.Execute(null);
        var replacement = new Server { Id = prior.Id, Name = prior.Name, Host = prior.Host, Port = prior.Port };
        vm.Data.Servers.Clear(); vm.Data.Servers.Add(replacement); vm.SelectedServer = replacement;
        pending.SetResult(new(54, LatencyMode.HttpsGet, DateTimeOffset.UtcNow));
        while (!vm.PingServer.CanExecute(null)) await Task.Delay(10, deadline.Token);
        if (prior.LatencyMs is not null || replacement.LatencyMs is not null) throw new InvalidOperationException("Replaced server instances must reject stale latency.");
        pending = new(); vm.Data.Servers.Clear(); vm.PingServer.Execute(null);
        pending.SetResult(new(41, LatencyMode.HttpsGet, DateTimeOffset.UtcNow));
        while (!vm.PingServer.CanExecute(null)) await Task.Delay(10, deadline.Token);
        if (replacement.LatencyMs != 41) throw new InvalidOperationException("A retained active server removed from a subscription must still allow manual ping.");
        report.Add("Controlled latency races: GET → HEAD → GET and replaced nodes reject stale results; retained selected node can still be measured.");
    }
    private static async Task CheckLiveLatencySortingAsync(List<string> report)
    {
        var store = new StateStore(Path.Combine(Root, "live-ping-regression"));
        var data = new AppState();
        var slow = new Server { Name = "A pending", Host = "127.0.0.1", Port = 9 };
        var fast = new Server { Name = "Z fast", Host = "127.0.0.1", Port = 9 };
        data.Servers.Add(slow); data.Servers.Add(fast); data.SelectedServerId = slow.Id; store.Save(data);
        var results = new Dictionary<string, TaskCompletionSource<LatencyResult>> { [slow.Id] = new(), [fast.Id] = new() };
        using var vm = new MainViewModel(store, new ServiceClient(), null, (node, _, _, _, _) => results[node.Id].Task);
        vm.ListMode = true; vm.SortIndex = 1; vm.PingAll.Execute(null);
        results[fast.Id].SetResult(new(42, LatencyMode.HttpsGet, DateTimeOffset.UtcNow));
        await Task.Delay(250);
        if (!vm.Scanning || vm.ScanTotal != 2 || vm.ScanCompleted != 1 || vm.ServerRows[0].Left.Id != fast.Id || vm.SelectedServer?.Id != slow.Id)
            throw new InvalidOperationException("Green probes must rise during a running scan without changing the selected server.");
        results[slow.Id].SetResult(new(null, LatencyMode.HttpsGet, DateTimeOffset.UtcNow, true));
        using var done = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (vm.Scanning) await Task.Delay(10, done.Token);
        if (vm.ScanCompleted != 2 || vm.ServerRows[0].Left.Id != fast.Id) throw new InvalidOperationException("Timeouts must stay below successful probes.");
        int started = 0;
        using var cancelVm = new MainViewModel(store, new ServiceClient(), null, async (_, mode, _, token, _) =>
        {
            started++;
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new(null, mode, DateTimeOffset.UtcNow);
        });
        cancelVm.PingAll.Execute(null);
        if (started != 2 || !cancelVm.CancelPing.CanExecute(null)) throw new InvalidOperationException("Scan cancellation must be available.");
        cancelVm.CancelPing.Execute(null);
        await cancelVm.StopScansAsync();
        if (cancelVm.Scanning || cancelVm.ScanCompleted != 0 || cancelVm.CancelPing.CanExecute(null))
            throw new InvalidOperationException("Canceled probes must leave a stopped scan and accurate counts.");
        report.Add("Live ping sorting: completed green server rises while other probes remain pending; selected server remains unchanged.");
    }
    private static async Task CheckScanViewportAsync(MainWindow window, MainViewModel vm, HomeView home, ServersView servers, ScrollViewer scroll, List<string> report)
    {
        var scanButton = (Button)servers.FindName("ScanButton");
        var extra = Enumerable.Range(0, 40).Select(i => new Server { Name = $"Node {i:00}", Host = "127.0.0.1", Port = i + 30 }).ToList();
        foreach (var node in extra) vm.Data.Servers.Add(node);
        vm.RefreshServers();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        foreach (var list in new[] { false, true })
        {
            vm.ListMode = list;
            vm.SortIndex = 1;
            window.UpdateLayout();
            scroll.ScrollToTop(); await Task.Delay(120); window.UpdateLayout();
            scroll.ScrollToVerticalOffset(440); await Task.Delay(150); window.UpdateLayout();
            var position = scroll.VerticalOffset;
            var top = scanButton.TranslatePoint(new(), window).Y;
            if (position < 350 || top < 45 || top > window.ActualHeight - 60 || ((SnowRunner)home.FindName("HeroMascot")).IsRunning)
                throw new InvalidOperationException($"Expected the scan toolbar in view and runner stopped, offset={position}, button={top}");
            var slots = vm.ServerRows.ToArray();
            var order = slots.Select(s => s.Left).ToArray();
            scanButton.Focus();
            var peer = new System.Windows.Automation.Peers.ButtonAutomationPeer(scanButton);
            ((System.Windows.Automation.Provider.IInvokeProvider)peer).Invoke();
            while (!vm.Scanning) await Task.Delay(20, limit.Token);
            void AssertPosition()
            {
                window.UpdateLayout();
                if (Math.Abs(scroll.VerticalOffset - position) > 1 || Math.Abs(scanButton.TranslatePoint(new(), window).Y - top) > 1 ||
                    !slots.SequenceEqual(vm.ServerRows))
                    throw new InvalidOperationException($"Scan moved viewport: {position} to {scroll.VerticalOffset}, top={top} to {scanButton.TranslatePoint(new(), window).Y}, list={list}, completed={vm.ScanCompleted}, focus={System.Windows.Input.Keyboard.FocusedElement?.GetType().Name}.");
            }
            if (!list)
            {
                await Task.Delay(240, limit.Token);
                AssertPosition();
                Capture(window, "Home-Checking");
            }
            while (vm.Scanning) { await Task.Delay(45, limit.Token); AssertPosition(); }
            await Task.Delay(170); AssertPosition();
            if (vm.ScanCompleted != vm.Data.Servers.Count || order.SequenceEqual(vm.ServerRows.Select(s => s.Left)))
                throw new InvalidOperationException("Expected a complete scan with an actual latency reorder.");
        }
        foreach (var node in extra) vm.Data.Servers.Remove(node);
        vm.ListMode = false;
        report.Add("Home network actions, two-column default, list and tile scan scroll positions, and off-screen runner suspension passed.");
    }

    private static async Task CheckHomeVirtualizationAsync(MainWindow window, MainViewModel vm, List<string> report)
    {
        vm.Go("Home"); window.UpdateLayout();
        var original = vm.Data.Servers.ToArray();
        for (var i = 0; i < 1000; i++) vm.Data.Servers.Add(new() { Id = "home-stress-" + i, Name = "Server " + i, Host = "127.0.0.1", Port = 9 });
        vm.RefreshServers(); await Task.Delay(150); window.UpdateLayout();
        var home = Descendants(window).OfType<HomeView>().Single(); var list = (ListBox)home.FindName("HomeScroll");
        var scroll = Descendants(list).OfType<ScrollViewer>().First(); scroll.ScrollToEnd(); await Task.Delay(150); window.UpdateLayout();
        if (list.Items.Count != vm.ServerRows.Count + 1 || Descendants(list).OfType<ListBoxItem>().Count() >= 80 || scroll.VerticalOffset <= 0 || Descendants(home).OfType<ScrollViewer>().Count(v => v.IsVisible && v.ComputedVerticalScrollBarVisibility == Visibility.Visible) != 1) throw new InvalidOperationException("Home must virtualize 1000 servers with one shared scroll surface.");
        foreach (var node in vm.Data.Servers.Except(original).ToArray()) vm.Data.Servers.Remove(node);
        vm.Data.Servers.Clear(); vm.RefreshServers(); scroll.ScrollToTop(); await Task.Delay(100); window.UpdateLayout();
        if (((FrameworkElement)home.FindName("HomeEmptyServers")).Visibility != Visibility.Visible) throw new InvalidOperationException("Empty Home must retain its add-subscription guidance.");
        Capture(window, "Home-Empty");
        foreach (var node in original) vm.Data.Servers.Add(node); vm.RefreshServers(); window.UpdateLayout();
        report.Add("Home: one scroll surface, 1000-server virtualization, empty subscription guidance, matched dock geometry, public and local IP labels.");
    }

    private static void CheckNetworkEditors(List<string> report)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "bin"));
            Directory.CreateDirectory(Path.Combine(root.FullName, "lists"));
            File.WriteAllBytes(Path.Combine(root.FullName,"bin","winws.exe"), []);
            foreach (var name in new[] {"general.bat","general (ALT).bat","service.bat","other.bat"})
                File.WriteAllBytes(Path.Combine(root.FullName,name),[]);
            if (!Dialogs.ObhodProfiles(root.FullName).SequenceEqual(new[] {"general.bat","general (ALT).bat"}))
                throw new InvalidOperationException("Only selectable Obhod profiles belong in the list.");
            var settings = new Settings { ObhodFolder = root.FullName };
            Dialogs.RenderObserver = w => w.Dispatcher.BeginInvoke(new Action(() =>
            {
                var profiles = Descendants(w).OfType<ComboBox>().Single();
                profiles.SelectedItem = "general (ALT).bat"; w.UpdateLayout(); Capture(w,"Obhod"); w.Close();
            }));
            Dialogs.ManageObhod(settings, () => {});
            if (settings.ObhodProfile != "general (ALT).bat") throw new InvalidOperationException("Profile choice was not retained.");
            Dialogs.RenderObserver = w => w.Dispatcher.BeginInvoke(new Action(() =>
            {
                foreach (var expander in Descendants(w).OfType<Expander>()) expander.IsExpanded = true;
                w.UpdateLayout();
                // Site to check, then the user's list and the exclusions.
                var inputs = Descendants(w).OfType<TextBox>().ToArray();
                if (inputs.Length != 3 || inputs[0].Text != "youtube.com") { w.Close(); throw new InvalidOperationException("Bypass editor must offer a site check and both lists."); }
                inputs[1].Text = "^exact.example\n192.0.2.1"; inputs[2].Text = "exclude.example";
                w.UpdateLayout(); Capture(w,"Direct-Lists");
                Descendants(w).OfType<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            var direct = Dialogs.DirectPolicyEditor(null, root.FullName);
            if (direct?.Include.Length != 2 || direct.Exclude.Single() != "exclude.example") throw new InvalidOperationException("Direct list editor lost entries.");
            Dialogs.RenderObserver = w => w.Dispatcher.BeginInvoke(new Action(() =>
            {
                Descendants(w).OfType<TextBox>().Single().Text = "fixture.example\n192.0.2.25";
                w.UpdateLayout(); Capture(w,"Guard-List");
                Descendants(w).OfType<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            var saved = Dialogs.Lines("Защита выбранных адресов","Домены и IP/CIDR",[], lines => DestinationGuard.Parse(lines).Entries);
            if (saved?.Length != 2 || !saved.Contains("192.0.2.25/32")) throw new InvalidOperationException("Guard editor lost a target.");
            report.Add("Protected destination and direct-list editors save normalized entries; external profile selection persisted without launching a tool.");
        }
        finally { Dialogs.RenderObserver = null; root.Delete(true); }
    }
    /// <summary>Folders keep their rules together, move as a block, and leave the rules when removed.</summary>
    private static void CheckMergeIntoGroup(MainViewModel vm)
    {
        var top = new RoutingRule { Name = "top", Values = ["top.example"] };
        var a = new RoutingRule { Name = "a", Values = ["a.example"], UseVpn = true };
        var b = new RoutingRule { Name = "b", Values = ["b.example"], UseVpn = false };
        var bottom = new RoutingRule { Name = "bottom", Values = ["bottom.example"] };
        var count = vm.ActiveProfile.Rules.Count;
        foreach (var rule in new[] { top, a, bottom, b }) vm.ActiveProfile.Rules.Add(rule);
        vm.RulesChanged();
        var folder = vm.CreateFolder("Fixture", "Rose", "Star", [a, b]);
        int At(RoutingRule rule) => vm.ActiveProfile.Rules.IndexOf(rule);
        if (At(b) != At(a) + 1 || b.Target != RouteTarget.Direct || a.Target != RouteTarget.Vpn) throw new InvalidOperationException("Folder rules must stay together and keep their routes.");
        var header = vm.VisibleRules.OfType<FolderRow>().Single(r => r.Folder == folder);
        if (vm.VisibleRules.IndexOf(header) + 1 != vm.VisibleRules.IndexOf(a) || !a.Nested) throw new InvalidOperationException("Folder rules must be shown under their folder.");
        vm.MoveFolder(folder, -1);
        if (At(a) != count || At(top) != count + 2) throw new InvalidOperationException("A folder must move as one block.");
        vm.MoveToFolder(bottom, folder);
        if (bottom.FolderId != folder.Id || At(bottom) != At(b) + 1) throw new InvalidOperationException("A rule moved into a folder must join its end.");
        folder.Collapsed = true; vm.RulesChanged();
        if (vm.VisibleRules.Contains(a)) throw new InvalidOperationException("A collapsed folder must hide its rules.");
        vm.RemoveFolder(folder, deleteRules: false);
        if (a.FolderId is not null || !vm.ActiveProfile.Rules.Contains(a)) throw new InvalidOperationException("Removing a folder must keep its rules.");
        foreach (var rule in new[] { top, a, b, bottom }) vm.ActiveProfile.Rules.Remove(rule);
        vm.RulesChanged();
    }
    private static void CheckNewestRules(MainViewModel vm, List<string> report)
    {
        var prior = vm.ActiveProfile.Rules.ToArray();
        var first = new RoutingRule { Name = "First dated rule", Values = ["first.example.com"], CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-1) };
        var newest = new RoutingRule { Name = "Newest dated rule", Values = ["newest.example.com"], CreatedAt = DateTimeOffset.UtcNow };
        if (vm.RuleSortIndex != 1) throw new InvalidOperationException("Rules must open in priority order.");
        vm.RuleSortIndex = 0;
        vm.ActiveProfile.Rules.Add(first); vm.ActiveProfile.Rules.Add(newest); vm.RulesChanged();
        if (!ReferenceEquals(vm.VisibleRules[0], newest) || !vm.ActiveProfile.Rules.Take(prior.Length).SequenceEqual(prior)) throw new InvalidOperationException("Newest display must not change rule execution order.");
        var editor = new RuleEditor(newest, vm.Data.Servers); editor.NameField.Text = "Edited newest";
        if (editor.Build().CreatedAt != newest.CreatedAt) throw new InvalidOperationException("Editing must preserve creation time.");
        vm.RuleSortIndex = 1;
        if (!vm.VisibleRules.SequenceEqual(vm.ActiveProfile.Rules.OrderBy(r => r.SystemProtection ? 0 : 1))) throw new InvalidOperationException("Priority view must show execution order.");
        int At(RoutingRule rule) => vm.ActiveProfile.Rules.IndexOf(rule);
        if (newest.Priority != vm.VisibleRules.Count || !first.CanMoveDown || newest.CanMoveDown) throw new InvalidOperationException("Priority numbers and arrow availability must follow execution order.");
        vm.MoveRule(newest, -1);
        if (At(newest) != At(first) - 1 || newest.Priority != first.Priority - 1) throw new InvalidOperationException("Arrow move must swap neighbours.");
        vm.Reorder(newest, first, after: true);
        if (At(newest) != At(first) + 1) throw new InvalidOperationException("Dropping below a rule must place it right after that rule.");
        var guarded = new RoutingRule { Name = "Protected fixture", Kind = RuleKind.Application, Values = ["fixture.exe"], SystemProtection = true };
        vm.ActiveProfile.Rules.Add(guarded); vm.RulesChanged();
        if (!ReferenceEquals(vm.VisibleRules[0], guarded) || guarded.CanMoveDown && ((RoutingRule)vm.VisibleRules[1]).SystemProtection == false) throw new InvalidOperationException("Protected rules must form the first group.");
        var before = vm.ActiveProfile.Rules.ToArray(); vm.Reorder(guarded, newest, after: true);
        if (!vm.ActiveProfile.Rules.SequenceEqual(before)) throw new InvalidOperationException("A rule must not move across precedence groups.");
        vm.ActiveProfile.Rules.Remove(guarded); vm.RulesChanged();
        vm.ActiveProfile.Rules.Remove(first); vm.ActiveProfile.Rules.Remove(newest); vm.RuleSortIndex = 1; vm.RulesChanged();
        report.Add("Newest-first display, independent priority order and preserved creation time on edit passed.");
    }
    private static void CheckRuleEditor(Window dialog, MainViewModel vm)
    {
        var editor = Descendants(dialog).OfType<RuleEditor>().Single();
        var choices = Descendants(editor).OfType<RadioButton>().ToArray();
        if (choices.Length != 6 || choices.Any(c => c.ActualHeight < 44 || c.ActualWidth < 180)) throw new InvalidOperationException("Rule type choices need full, equal-sized hit areas.");
        foreach (var (kind, value) in new[] { (RuleKind.Application, "Telegram.exe"), (RuleKind.GeoSite, "openai"), (RuleKind.Site, "figma.com"), (RuleKind.Contains, "claude"), (RuleKind.GeoIp, "telegram"), (RuleKind.Network, "192.168.1.0/24") })
        {
            editor.SelectKind(kind); editor.ValueField.Text = value; editor.NameField.Clear();
            var rule = editor.Build(); if (rule.Kind != kind || rule.Name.Length == 0 || rule.Values.Count != 1) throw new InvalidOperationException("Rule type or optional name was not saved correctly.");
        }
        editor.SelectKind(RuleKind.Application); editor.ValueField.Text = "Telegram.exe";
        editor.ServerField.SelectedIndex = 2; editor.SelectAction(true);
        if (editor.Build().ServerId != vm.Data.Servers[1].Id) throw new InvalidOperationException("Explicit server selection was lost.");
        editor.SelectAction(false);
        if (editor.ServerField.IsEnabled || editor.Build().UseVpn || editor.Build().ServerId is not null) throw new InvalidOperationException("Direct rules cannot use a VPN server.");
        editor.SelectDirection(RouteTarget.NetBird);
        if (editor.ServerField.IsEnabled || editor.Build().Target != RouteTarget.NetBird) throw new InvalidOperationException("NetBird uses its own route.");
        editor.SelectDirection(RouteTarget.Block);
        if (editor.Build().Target != RouteTarget.Block) throw new InvalidOperationException("Block rules must retain their destination.");
        editor.SelectAction(true); editor.ServerField.SelectedIndex = 0;
        dialog.UpdateLayout();
        foreach (var button in Descendants(dialog).OfType<Button>().Where(b => b.IsDefault || b.Content as string == "Отмена"))
            if (button.ActualHeight < 44 || button.ActualWidth < 200) throw new InvalidOperationException("Dialog action buttons are compressed.");
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject d) { for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var child = VisualTreeHelper.GetChild(d, i); yield return child; foreach (var x in Descendants(child)) yield return x; } }
}
