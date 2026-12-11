using System.Windows.Media;

namespace Bebekon.App;

public static partial class Dialogs
{
    /// <summary>
    /// zapret settings: import a folder once (UAC), choose a profile with a plain description, or let
    /// Bebekon try every profile and keep the fastest one that opens the test sites.
    /// </summary>
    internal static void ZapretSettings(MainViewModel vm)
    {
        var w = Shell(I18n.T("Zapret · профили и списки", "Zapret · profiles and lists"), out var body);
        w.Width = 650;
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
        var detail = MutedText(""); detail.Margin = new(0, 5, 0, 0);
        var badge = new Border { CornerRadius = new(12), Padding = new(14), Margin = new(0, 0, 0, 12) };
        badge.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
        var details = new StackPanel(); details.Children.Add(status); details.Children.Add(detail);
        badge.Child = details; body.Children.Add(badge);
        var buttons = new WrapPanel { Margin = new(0, 0, 0, 8) };
        var import = new Button { Content = IconText("Folder", I18n.T("Выбрать папку…", "Choose folder…")), Margin = new(0, 0, 8, 0) };
        var reuse = new Button { Content = IconText("Refresh", I18n.T("Обновить из этой папки", "Refresh from this folder")) };
        buttons.Children.Add(import); buttons.Children.Add(reuse); body.Children.Add(buttons);
        var source = MutedText(""); source.TextTrimming = TextTrimming.CharacterEllipsis;
        source.TextWrapping = TextWrapping.NoWrap; source.Margin = new(0, 7, 0, 12);
        body.Children.Add(source);
        body.Children.Add(MutedText(I18n.T(
            "Поддерживаются Zapret и Zapret 2. Выберите папку с bin, lists и general*.bat. Для Zapret 2 нужна также папка lua. После проверки Windows запросит разрешение на импорт защищённой копии.",
            "Choose a Zapret or Zapret 2 folder with bin, lists and general*.bat. Zapret 2 also needs lua. Windows will ask for permission to import a protected copy after validation.")));

        // Profile.
        body.Children.Add(new TextBlock { Text = I18n.T("Профиль", "Profile"), FontWeight = FontWeights.SemiBold, Margin = new(0, 6, 0, 6) });
        var profiles = new ComboBox { MinHeight = 40, IsTextSearchEnabled = true, MaxDropDownHeight = 300 };
        System.Windows.Automation.AutomationProperties.SetName(profiles, I18n.T("Профиль Zapret", "Zapret profile"));
        var summary = MutedText(""); summary.Margin = new(0, 6, 0, 0);
        body.Children.Add(profiles); body.Children.Add(summary);

        // Automatic search.
        var card = new Border { CornerRadius = new(12), Padding = new(14), Margin = new(0, 12, 0, 4), BorderThickness = new(1) };
        card.SetResourceReference(Border.BackgroundProperty, "CardHover"); card.SetResourceReference(Border.BorderBrushProperty, "Border");
        var search = new StackPanel(); card.Child = search; body.Children.Add(card);
        search.Children.Add(new TextBlock { Text = I18n.T("Подобрать рабочий профиль автоматически", "Find a working profile automatically"), FontWeight = FontWeights.SemiBold });
        search.Children.Add(MutedText(I18n.T("Bebekon по очереди включит каждый профиль и откроет сайты напрямую. Выберет самый быстрый из тех, что открыли все сайты. Обычно 2–4 минуты. Голос Discord так не проверить — только сайты.",
            "Bebekon turns on each profile in turn and opens the sites directly, then keeps the fastest that opened them all. Usually 2–4 minutes. Discord voice can't be checked this way — sites only.")));
        var sitesRow = new Grid(); sitesRow.ColumnDefinitions.Add(new()); sitesRow.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var sites = new TextBox { Text = vm.Settings.ZapretSites, MinHeight = 40, VerticalContentAlignment = VerticalAlignment.Center };
        var run = new Button { Content = IconText("Bolt", I18n.T("Подобрать", "Find")), Style = (Style)Application.Current.Resources["AccentButton"], MinHeight = 40, Margin = new(8, 0, 0, 0), Padding = new(14, 0, 14, 0) };
        Grid.SetColumn(run, 1); sitesRow.Children.Add(sites); sitesRow.Children.Add(run); search.Children.Add(sitesRow);
        var results = new StackPanel { Margin = new(0, 10, 0, 0) };
        search.Children.Add(new ScrollViewer { Content = results, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var verdict = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new(0, 8, 0, 0) }; search.Children.Add(verdict);

        // Lists.
        var lists = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new(0, 10, 0, 0) }; body.Children.Add(lists);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0) }; error.SetResourceReference(TextBlock.ForegroundProperty, "Danger"); body.Children.Add(error);

        CancellationTokenSource? searching = null;
        bool importing = false, changing = false, rendering = false;
        string folder = vm.Settings.ObhodFolder ?? "";
        void Show()
        {
            rendering = true;
            var state = vm.ZapretState;
            status.Text = vm.ZapretSummary;
            status.SetResourceReference(TextBlock.ForegroundProperty, state is { Running: true } ? "Success" : state?.Error is not null ? "Warning" : "Text");
            var names = state?.Profiles ?? []; var notes = state?.Summaries ?? [];
            detail.Text = state?.Imported is { } time
                ? I18n.T($"Профилей: {names.Length} · Импорт {time.LocalDateTime:dd.MM.yyyy HH:mm}", $"{names.Length} profiles · Imported {time.LocalDateTime:dd.MM.yyyy HH:mm}")
                : I18n.T("Работает отдельно от VPN. Для сайтов по правилам выберите Direct.", "Runs separately from VPN. Use Direct for the relevant sites.");
            profiles.Items.Clear();
            for (var i = 0; i < names.Length; i++) profiles.Items.Add(new ComboBoxItem { Content = names[i], Tag = i < notes.Length ? notes[i] : "" });
            profiles.SelectedItem = profiles.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Content == vm.Settings.ZapretProfile) ?? profiles.Items.OfType<ComboBoxItem>().FirstOrDefault();
            summary.Text = profiles.SelectedItem is ComboBoxItem picked ? (string)picked.Tag : "";
            var available = !importing && !changing && searching is null;
            run.IsEnabled = !importing && !changing && names.Length > 0;
            sites.IsEnabled = available;
            profiles.IsEnabled = available && names.Length > 0;
            lists.IsEnabled = available && state?.Installed == true;
            import.IsEnabled = available;
            reuse.IsEnabled = available;
            reuse.Visibility = source.Visibility = string.IsNullOrWhiteSpace(folder) ? Visibility.Collapsed : Visibility.Visible;
            reuse.Content = IconText("Refresh", state?.Installed == true
                ? I18n.T("Обновить из этой папки", "Refresh from this folder")
                : I18n.T("Проверить и импортировать", "Check and import"));
            source.Text = folder; source.ToolTip = folder;
            rendering = false;
        }
        profiles.SelectionChanged += async (_, _) =>
        {
            if (rendering || changing || profiles.SelectedItem is not ComboBoxItem item) return;
            summary.Text = (string)item.Tag;
            var name = (string)item.Content;
            if (name == vm.Settings.ZapretProfile) return;
            try { error.Text = ""; changing = true; profiles.IsEnabled = run.IsEnabled = import.IsEnabled = reuse.IsEnabled = lists.IsEnabled = false; await vm.SelectZapretProfileAsync(name); }
            catch (UserError e) { error.Text = e.Message; }
            finally { changing = false; Show(); }
        };
        async Task ImportFolderAsync(string chosen)
        {
            if (importing || changing || searching is not null) return;
            try
            {
                error.Text = ""; importing = true; Show();
                status.Text = I18n.T("Проверяем файлы и профили…", "Checking files and profiles…");
                var compatible = await Task.Run(() => Zapret.ReadProfiles(chosen).Select(p => p.Profile).ToArray());
                if (compatible.Length == 0) throw new UserError(I18n.T("Нет совместимых профилей. Проверьте bin, lists, lua и general*.bat.", "No compatible profiles. Check bin, lists, lua and general*.bat."));
                if (!w.IsVisible) return;
                var kind = compatible.Any(p => p.Executable == "winws2.exe") ? "Zapret 2" : "Zapret";
                if (!Confirm(I18n.T($"Импортировать {kind}?", $"Import {kind}?"),
                    I18n.T($"Совместимых профилей: {compatible.Length}. Импортируйте только доверенную сборку. Служба запускает её с системными правами.",
                           $"{compatible.Length} compatible profiles. Only import a trusted package. The helper runs it with system privileges.") + Environment.NewLine + chosen)) return;
                status.Text = I18n.T("Импортируем защищённую копию…", "Importing a protected copy…");
                await vm.ImportZapretAsync(chosen);
                folder = chosen;
            }
            catch (UserError e) { error.Text = e.Message; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            { error.Text = I18n.T("Не удалось прочитать папку. Проверьте доступ и подключение диска.", "Could not read the folder. Check drive availability and access."); }
            finally { importing = false; Show(); }
        }
        import.Click += async (_, _) =>
        {
            var picker = new Microsoft.Win32.OpenFolderDialog { Title = I18n.T("Папка Zapret или Zapret 2", "Zapret or Zapret 2 folder") };
            if (Path.IsPathFullyQualified(folder) && Directory.Exists(folder)) picker.InitialDirectory = folder;
            if (picker.ShowDialog(w) == true) await ImportFolderAsync(picker.FolderName);
        };
        reuse.Click += async (_, _) => await ImportFolderAsync(folder);
        if (folder.Length == 0 && RenderObserver is null)
        {
            w.Loaded += async (_, _) =>
            {
                var detected = await Task.Run(() => DriveInfo.GetDrives()
                    .Where(d => d.DriveType == DriveType.Fixed).Select(d => Path.Combine(d.RootDirectory.FullName, "ZAPRET2"))
                    .FirstOrDefault(d => File.Exists(Path.Combine(d, "bin", "winws2.exe"))));
                if (w.IsVisible && !importing && !changing && searching is null && folder.Length == 0 && detected is not null)
                { folder = detected; Show(); }
            };
        }
        w.Closed += (_, _) => searching?.Cancel();
        run.Click += async (_, _) =>
        {
            if (searching is not null) { searching.Cancel(); return; }
            vm.Settings.ZapretSites = sites.Text.Trim();
            searching = new(); Show(); results.Children.Clear(); verdict.Text = ""; error.Text = "";
            run.Content = IconText("Close", I18n.T("Остановить", "Stop"));
            var rows = new Dictionary<string, TextBlock>();
            try
            {
                var trials = await vm.FindZapretProfileAsync((profile, trial) => Application.Current.Dispatcher.Invoke(() =>
                {
                    if (!rows.TryGetValue(profile, out var line)) { line = new TextBlock { FontSize = 12, Margin = new(0, 2, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis }; rows[profile] = line; results.Children.Add(line); line.BringIntoView(); }
                    line.Text = profile + " · " + (trial is null ? I18n.T("проверка…", "checking…") : trial.Works ? trial.MedianMs + I18n.T(" мс", " ms") : I18n.T("не открыл ", "failed ") + trial.Failed);
                    line.SetResourceReference(TextBlock.ForegroundProperty, trial is null ? "Muted" : trial.Works ? "Success" : "Danger");
                }), searching.Token);
                var best = trials.Where(t => t.Works).OrderBy(t => t.MedianMs).FirstOrDefault();
                verdict.Text = best is not null
                    ? I18n.T($"Лучший: {best.Profile} · {best.MedianMs} мс. Выбран{(vm.ZapretEnabled ? " и включён" : "; включите переключатель zapret")}.", $"Best: {best.Profile} · {best.MedianMs} ms. Selected{(vm.ZapretEnabled ? " and running" : "; turn the zapret switch on")}.")
                    : I18n.T("Ни один профиль не открыл все сайты. Обновите zapret (новые версии flowseal часто добавляют рабочие альты) или используйте для этих сайтов VPN.",
                             "No profile opened every site. Update zapret (new flowseal releases often add working profiles) or use VPN for these sites.");
            }
            catch (OperationCanceledException) { verdict.Text = I18n.T("Подбор остановлен. Сохранён лучший из проверенных профилей.", "Search stopped. The best profile tried so far is kept."); }
            catch (UserError e) { error.Text = e.Message; }
            finally { searching.Dispose(); searching = null; run.Content = IconText("Bolt", I18n.T("Подобрать", "Find")); Show(); }
        };
        foreach (var (file, label) in new[] {
            ("list-general-user.txt", I18n.T("Мои сайты", "My sites")), ("list-exclude-user.txt", I18n.T("Исключения сайтов", "Excluded sites")),
            ("ipset-all.txt", I18n.T("Сети профиля", "Profile networks")), ("ipset-exclude-user.txt", I18n.T("Исключения IP", "Excluded IPs")) })
        {
            var b = new Button { Content = IconText("List", label), Margin = new(0, 0, 6, 6), MinHeight = 36 };
            b.Click += async (_, _) =>
            {
                try
                {
                    error.Text = "";
                    var current = await vm.ReadZapretListAsync(file);
                    var description = file == "ipset-all.txt"
                        ? I18n.T("Пустой ipset-all.txt означает «все IP». Адреса ваших VPN-серверов Bebekon исключает сам.", "An empty ipset-all.txt means all IPs. Bebekon excludes your VPN servers itself.")
                        : I18n.T("По одной записи в строке. Изменения применятся сразу.", "One entry per line. Changes apply right away.");
                    var edited = Lines(label, description, current, entries => Zapret.ValidateList(file, entries), 4 * 1024 * 1024,
                        file.StartsWith("list-", StringComparison.Ordinal) ? () => PickFromRules(vm.ActiveProfile.Rules, vm.ActiveProfile.Folders, keywords: false)?.Where(e => DomainSets.KindOf(e) == RuleKind.Site).ToList() : null);
                    if (edited is not null) await vm.SaveZapretListAsync(file, edited);
                }
                catch (UserError e) { error.Text = e.Message; }
            };
            lists.Children.Add(b);
        }
        Show();
        var done = new Button { Content = I18n.T("Готово", "Done"), Style = (Style)Application.Current.Resources["AccentButton"], MinHeight = 44, Margin = new(0, 16, 0, 0), IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 160 };
        done.Click += (_, _) => w.Close(); body.Children.Add(done);
        w.ShowDialog();
    }
}
