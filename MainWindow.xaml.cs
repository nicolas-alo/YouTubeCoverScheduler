using Google.Apis.Auth.OAuth2;
using Google.Apis.Services;
using Google.Apis.Util.Store;
using Google.Apis.YouTube.v3;
using Google.Apis.YouTube.v3.Data;
using Microsoft.Win32;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YouTubeCoverSchedulerV1;

public partial class MainWindow : Window
{
    private const string DefaultVideoId = "kOZ9w9H6SAE";
    private const string AppName = "YouTube Cover Scheduler V2";
    private static readonly string DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YouTubeCoverSchedulerV2");
    private static readonly string ConfigPath = Path.Combine(DataFolder, "config.json");
    private static readonly string CredentialsPath = Path.Combine(AppContext.BaseDirectory, "client_secret.json");
    private static readonly string TokenFolder = Path.Combine(DataFolder, "token_youtube");
    private static readonly string[] Scopes = { "https://www.googleapis.com/auth/youtube" };

    private static readonly string[] DefaultPrograms =
    {
        "Hoja de Ruta", "Osea... Digamos", "Peína", "Mucho humo", "Entre Líneas", "Faltaba Más",
        "María Delirio", "Cultura retro", "Tercer tiempo", "El Litoral Campo", "Listo, chau", "Entrevistas con código"
    };

    private ConfigModel _config = new();
    private YouTubeService? _youtube;
    private readonly System.Windows.Threading.DispatcherTimer _timer;
    private readonly Dictionary<int, DateTime> _lastAttempt = new();
    private readonly Dictionary<int, DateOnly> _lastSuccess = new();
    private bool _busy;
    private DateTime _lastStatusRefresh = DateTime.MinValue;
    private List<PlaylistInfo> _playlists = new();

    public MainWindow()
    {
        InitializeComponent();
        Directory.CreateDirectory(DataFolder);
        LoadConfig();
        EnsureDefaultPrograms();
        DateText.Text = DateTime.Now.ToString("dd/MM/yyyy HH:mm");
        _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += Timer_Tick;
        _timer.Start();
        UpdateScheduleUi();
        RenderPrograms();
        RenderConfigPrograms();
    }

    private void LoadConfig()
    {
        try
        {
            if (File.Exists(ConfigPath)) _config = JsonSerializer.Deserialize<ConfigModel>(File.ReadAllText(ConfigPath)) ?? new ConfigModel();
        }
        catch { _config = new ConfigModel(); }
        if (string.IsNullOrWhiteSpace(_config.GeneralVideoId)) _config.GeneralVideoId = DefaultVideoId;
        _config.RemovedPrograms ??= new List<string>();
        ApplyConfigToUi();
    }

    private void EnsureDefaultPrograms()
    {
        _config.RemovedPrograms ??= new List<string>();
        if (_config.Programs.Count == 0)
            _config.Programs = DefaultPrograms
                .Where(n => !_config.RemovedPrograms.Contains(n, StringComparer.OrdinalIgnoreCase))
                .Select(n => new ProgramModel { Name = n }).ToList();
        else
        {
            foreach (var name in DefaultPrograms)
                if (!_config.RemovedPrograms.Contains(name, StringComparer.OrdinalIgnoreCase) &&
                    !_config.Programs.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                    _config.Programs.Add(new ProgramModel { Name = name });
        }
        SaveConfig();
    }

    private void ApplyConfigToUi()
    {
        GeneralVideoIdText.Text = _config.GeneralVideoId;
        GeneralVideoIdDisplay.Text = _config.GeneralVideoId;
        Time1.Text = _config.Time1;
        Time2.Text = _config.Time2;
        GeneralTitleText.Text = string.IsNullOrWhiteSpace(_config.GeneralTitle)
            ? "# 🔴 EN VIVO | CÁMARAS Y NOTICIAS DE CORRIENTES CAPITAL - 24 HORAS"
            : _config.GeneralTitle;
        Path1.Text = string.IsNullOrWhiteSpace(_config.Image1) ? "No seleccionada" : _config.Image1;
        Path2.Text = string.IsNullOrWhiteSpace(_config.Image2) ? "No seleccionada" : _config.Image2;
        SetPreview(Preview1, Empty1, _config.Image1);
        SetPreview(Preview2, Empty2, _config.Image2);
        RenderActiveTransmission();
        UpdateStreamingUi();
    }

    private void SaveConfig()
    {
        _config.Time1 = Time1.Text.Trim();
        _config.Time2 = Time2.Text.Trim();
        _config.GeneralTitle = GeneralTitleText.Text.Trim();
        Directory.CreateDirectory(DataFolder);
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true }));
    }

    private void TabV1_Click(object sender, RoutedEventArgs e) => SelectTab(0);
    private void TabV2_Click(object sender, RoutedEventArgs e) => SelectTab(1);
    private void TabConfig_Click(object sender, RoutedEventArgs e) => SelectTab(2);
    private void SelectTab(int index)
    {
        MainTabs.SelectedIndex = index;
        TabV1.Background = index == 0 ? (Brush)FindResource("Accent") : (Brush)new SolidColorBrush(Color.FromRgb(42,47,56));
        TabV2.Background = index == 1 ? (Brush)FindResource("Accent") : (Brush)new SolidColorBrush(Color.FromRgb(42,47,56));
        TabConfig.Background = index == 2 ? (Brush)FindResource("Accent") : (Brush)new SolidColorBrush(Color.FromRgb(42,47,56));
        if (index == 1) RenderPrograms();
        if (index == 2) RenderConfigPrograms();
    }

    private async void LinkGeneralVideoButton_Click(object sender, RoutedEventArgs e)
    {
        var candidate = GeneralVideoIdText.Text.Trim();
        if (string.IsNullOrWhiteSpace(candidate))
        {
            MessageBox.Show("Ingresá el ID del directo 24 HS.", "Configuración", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_youtube == null)
        {
            MessageBox.Show("Primero conectá YouTube para validar y vincular el ID.", "Configuración", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var request = _youtube.Videos.List("snippet,status");
            request.Id = candidate;
            var response = await request.ExecuteAsync();
            if (response.Items.Count == 0)
            {
                MessageBox.Show("YouTube no encontró un video con ese ID en el canal autorizado.", "Configuración", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var video = response.Items[0];
            if (MessageBox.Show($"¿Vincular este video como DIRECTO GENERAL 24 HS?\n\n{video.Snippet.Title}\nID: {candidate}",
                "Confirmar vínculo", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            _config.GeneralVideoId = candidate;
            _config.GeneralTitle = video.Snippet.Title ?? _config.GeneralTitle;
            _config.GeneralThumbnailUrl = video.Snippet.Thumbnails?.Medium?.Url ?? video.Snippet.Thumbnails?.Default__?.Url ?? "";
            GeneralVideoIdDisplay.Text = candidate;
            GeneralTitleText.Text = _config.GeneralTitle;
            SaveConfig();
            await RefreshYouTubeStatusAsync();
            MessageBox.Show("El directo general 24 HS quedó vinculado correctamente.", "Configuración", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(GetFriendlyError(ex), "No se pudo vincular el directo", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ProgramButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateConfig(true)) return;
        SaveConfig();
        ScheduleStatus.Text = "PROGRAMADOR ACTIVO";
        UpdateScheduleUi();
    }

    private bool ValidateConfig(bool showMessage)
    {
        if (!TimeSpan.TryParseExact(Time1.Text.Trim(), @"hh\:mm", null, out _) || !TimeSpan.TryParseExact(Time2.Text.Trim(), @"hh\:mm", null, out _))
        {
            if (showMessage) MessageBox.Show("Las horas deben tener formato HH:MM. Ejemplo: 08:00", "Configuración", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (!string.IsNullOrWhiteSpace(_config.Image1) && !File.Exists(_config.Image1)) { if (showMessage) MessageBox.Show("La imagen 1 ya no existe."); return false; }
        if (!string.IsNullOrWhiteSpace(_config.Image2) && !File.Exists(_config.Image2)) { if (showMessage) MessageBox.Show("La imagen 2 ya no existe."); return false; }
        return true;
    }

    private void SelectImage1_Click(object sender, RoutedEventArgs e) => SelectImage(1);
    private void SelectImage2_Click(object sender, RoutedEventArgs e) => SelectImage(2);
    private void SelectImage(int slot)
    {
        var dlg = new OpenFileDialog { Title = $"Seleccionar portada {slot}", Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.gif|Todos los archivos|*.*", CheckFileExists = true };
        if (dlg.ShowDialog() != true) return;
        SetSlotImage(slot, dlg.FileName);
        SaveConfig();
    }
    private void ImageDragOver(object sender, DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    private void ImageDrop1(object sender, DragEventArgs e) => HandleImageDrop(1, e);
    private void ImageDrop2(object sender, DragEventArgs e) => HandleImageDrop(2, e);
    private void HandleImageDrop(int slot, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        var path = files?.FirstOrDefault(IsSupportedImage);
        if (path == null) { MessageBox.Show("Solamente JPG, JPEG, PNG o GIF.", "Imagen", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        SetSlotImage(slot, path); SaveConfig(); e.Handled = true;
    }
    private void SetSlotImage(int slot, string path)
    {
        if (slot == 1) { _config.Image1 = path; Path1.Text = path; SetPreview(Preview1, Empty1, path); }
        else { _config.Image2 = path; Path2.Text = path; SetPreview(Preview2, Empty2, path); }
    }
    private static bool IsSupportedImage(string path) => File.Exists(path) && Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".gif";
    private static void SetPreview(System.Windows.Controls.Image image, TextBlock empty, string? path)
    {
        try
        {
            if (image == null) return;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                image.Source = null;
                if (empty != null) empty.Visibility = Visibility.Visible;
                return;
            }
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            image.Source = bmp;
            if (empty != null) empty.Visibility = Visibility.Collapsed;
        }
        catch
        {
            if (image != null) image.Source = null;
            if (empty != null) empty.Visibility = Visibility.Visible;
        }
    }

    private void FinalizeButton_Click(object sender, RoutedEventArgs e) => _ = FinalizeActiveTransmissionAsync();

    private void RenderActiveTransmission()
    {
        if (ActiveGeneralText == null) return;
        var active = _config.ActiveTransmission;
        var has = active != null && !string.IsNullOrWhiteSpace(active.BroadcastId);
        FinalizeButton.IsEnabled = has && _youtube != null && !_busy;
        if (!has)
        {
            ActiveGeneralText.Text = string.IsNullOrWhiteSpace(_config.GeneralTitle) ? "DIRECTO: —" : $"DIRECTO: {_config.GeneralTitle}";
            ActiveUnlistedText.Text = "NO LISTADO: —";
            SetPreviewUrl(ActivePreview, _config.GeneralThumbnailUrl);
            return;
        }
        ActiveGeneralText.Text = $"DIRECTO: {active.GeneralTitle}";
        ActiveUnlistedText.Text = $"NO LISTADO: {active.EventTitle} · {active.Url}";
        SetPreview(ActivePreview, new TextBlock(), active.ImagePath);
    }

    private async Task FinalizeActiveTransmissionAsync()
    {
        if (_youtube == null) { MessageBox.Show("Primero conectá YouTube."); return; }
        var active = _config.ActiveTransmission;
        if (active == null || string.IsNullOrWhiteSpace(active.BroadcastId)) { MessageBox.Show("No hay un programa activo para finalizar."); return; }
        if (MessageBox.Show($"¿Finalizar {active.EventTitle}?\n\nSolo se finalizará este directo no listado y luego se intentará dejarlo PÚBLICO.\n\nEl directo 24 HS NO será modificado.", "Finalizar transmisión", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            _busy = true;
            FinalizeButton.IsEnabled = false;
            await CompleteBroadcastAsync(active.BroadcastId);
            await WaitForBroadcastCompleteAsync(active.BroadcastId);
            await SetVideoPublicAsync(active.BroadcastId);
            _config.LastPublicTransmission = active;
            _config.ActiveTransmission = null;
            SaveConfig();
            await RefreshYouTubeStatusAsync();
            RenderActiveTransmission();
            MessageBox.Show($"{active.EventTitle}\n\nFinalizado y cambiado a PÚBLICO.\n\nEl directo 24 HS no fue tocado.", "V2", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(GetFriendlyError(ex), "Finalizar transmisión", MessageBoxButton.OK, MessageBoxImage.Error);
            await RefreshYouTubeStatusAsync();
        }
        finally { _busy = false; RenderActiveTransmission(); }
    }

    private async Task CompleteBroadcastAsync(string broadcastId)
    {
        if (_youtube == null) throw new InvalidOperationException("YouTube no está conectado.");
        var req = _youtube.LiveBroadcasts.Transition(Google.Apis.YouTube.v3.LiveBroadcastsResource.TransitionRequest.BroadcastStatusEnum.Complete, broadcastId, "id,status");
        await req.ExecuteAsync();
    }

    private async Task WaitForBroadcastCompleteAsync(string broadcastId)
    {
        if (_youtube == null) throw new InvalidOperationException("YouTube no está conectado.");
        for (int i = 0; i < 20; i++)
        {
            var req = _youtube.LiveBroadcasts.List("id,status,snippet"); req.Id = broadcastId;
            var res = await req.ExecuteAsync();
            var item = res.Items.FirstOrDefault();
            if (item != null && string.Equals(item.Status.LifeCycleStatus, "complete", StringComparison.OrdinalIgnoreCase)) return;
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
        throw new TimeoutException("YouTube todavía no confirmó el estado COMPLETE del directo.");
    }

    private async Task SetVideoPublicAsync(string videoId)
    {
        if (_youtube == null) throw new InvalidOperationException("YouTube no está conectado.");
        var req = _youtube.Videos.List("status"); req.Id = videoId;
        var res = await req.ExecuteAsync();
        var item = res.Items.FirstOrDefault() ?? throw new InvalidOperationException("No se encontró el video terminado.");
        var update = new Video { Id = videoId, Status = new VideoStatus { PrivacyStatus = "public" } };
        await _youtube.Videos.Update(update, "status").ExecuteAsync();
    }

    private async Task RefreshYouTubeStatusAsync()
    {
        if (_youtube == null) { YouTube24Text.Text = "24 HS: —"; YouTubeUnlistedText.Text = "NO LISTADO: —"; YouTubeStatusPreview.Source = null; return; }
        try
        {
            var req = _youtube.Videos.List("snippet,status"); req.Id = _config.GeneralVideoId;
            var res = await req.ExecuteAsync();
            var general = res.Items.FirstOrDefault();
            if (general != null)
            {
                _config.GeneralTitle = general.Snippet.Title;
                _config.GeneralThumbnailUrl = general.Snippet.Thumbnails?.Medium?.Url ?? general.Snippet.Thumbnails?.Default__?.Url ?? "";
                SetPreviewUrl(YouTubeStatusPreview, _config.GeneralThumbnailUrl);
                SaveConfig();
                YouTube24Text.Text = $"24 HS: {general.Snippet.Title}";
            }
            else YouTube24Text.Text = "24 HS: —";
            var active = _config.ActiveTransmission;
            if (active == null || string.IsNullOrWhiteSpace(active.BroadcastId))
            {
                YouTubeUnlistedText.Text = "NO LISTADO: —";
                RenderActiveTransmission();
                return;
            }
            var br = _youtube.LiveBroadcasts.List("snippet,status"); br.Id = active.BroadcastId;
            var bres = await br.ExecuteAsync();
            var bi = bres.Items.FirstOrDefault();
            if (bi == null || string.Equals(bi.Status.LifeCycleStatus, "complete", StringComparison.OrdinalIgnoreCase))
            {
                YouTubeUnlistedText.Text = "NO LISTADO: —";
                RenderActiveTransmission();
                return;
            }
            YouTubeUnlistedText.Text = $"NO LISTADO: {bi.Snippet.Title}";
            RenderActiveTransmission();
        }
        catch { }
    }

    private static void SetPreviewUrl(System.Windows.Controls.Image image, string? url)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(url)) { image.Source = null; return; }
            image.Source = new BitmapImage(new Uri(url));
        }
        catch { image.Source = null; }
    }

    // Recuperación al conectar: consulta una sola vez los broadcasts activos de programas.
    // No usa ActiveTransmission del JSON como fuente de verdad y excluye el 24 HS.
    private async Task RecoverActiveProgramFromYouTubeAsync()
    {
        if (_youtube == null) return;

        try
        {
            var listRequest = _youtube.LiveBroadcasts.List("id,snippet,status");
            listRequest.Mine = true;
            listRequest.MaxResults = 50;
            var response = await listRequest.ExecuteAsync();

            var candidates = response.Items
                .Where(b => b?.Id != null)
                .Where(b => !string.Equals(b.Id, _config.GeneralVideoId, StringComparison.OrdinalIgnoreCase))
                .Where(b => b.Status?.LifeCycleStatus == "ready" ||
                            b.Status?.LifeCycleStatus == "testing" ||
                            b.Status?.LifeCycleStatus == "live")
                .Where(b => !string.IsNullOrWhiteSpace(b.Snippet?.Title))
                .Where(b => _config.Programs.Any(p =>
                    b.Snippet!.Title.StartsWith(p.Name + " - ", StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(b => b.Snippet?.PublishedAt ?? DateTime.MinValue)
                .ToList();

            var found = candidates.FirstOrDefault();

            if (found == null)
            {
                _config.ActiveTransmission = null;
                SaveConfig();
                RenderActiveTransmission();
                return;
            }

            var program = _config.Programs.FirstOrDefault(p =>
                found.Snippet!.Title.StartsWith(p.Name + " - ", StringComparison.OrdinalIgnoreCase));

            if (program == null) return;

            _config.ActiveTransmission = new ActiveTransmissionModel
            {
                ProgramName = program.Name,
                BroadcastId = found.Id,
                EventTitle = found.Snippet.Title,
                GeneralTitle = _config.GeneralTitle,
                ImagePath = program.ImagePath,
                Url = "https://www.youtube.com/watch?v=" + found.Id
            };

            SaveConfig();
            RenderActiveTransmission();
        }
        catch
        {
            // La recuperación nunca debe impedir que la aplicación siga funcionando.
        }
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ConnectButton.IsEnabled = false; StatusText.Text = "CONECTANDO..."; StatusDot.Fill = FindResource("Accent") as Brush;
            if (!File.Exists(CredentialsPath))
            {
                var dlg = new OpenFileDialog { Title = "Seleccionar client_secret.json", Filter = "JSON|*.json", CheckFileExists = true };
                if (dlg.ShowDialog() != true) throw new InvalidOperationException("No se seleccionó client_secret.json.");
                File.Copy(dlg.FileName, CredentialsPath, true);
            }
            using var stream = new FileStream(CredentialsPath, FileMode.Open, FileAccess.Read);
            var secrets = GoogleClientSecrets.FromStream(stream).Secrets;
            var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(secrets, Scopes, "user", CancellationToken.None, new FileDataStore(TokenFolder, true));
            _youtube = new YouTubeService(new BaseClientService.Initializer { HttpClientInitializer = credential, ApplicationName = AppName });
            var request = _youtube.Videos.List("snippet,status"); request.Id = _config.GeneralVideoId;
            var response = await request.ExecuteAsync();
            if (response.Items.Count == 0) throw new InvalidOperationException("No se encontró el directo general kOZ9w9H6SAE en la cuenta autorizada.");
            StatusText.Text = "CONECTADO A YOUTUBE"; StatusDot.Fill = FindResource("Green") as Brush;
            await LoadPlaylistsAsync();
            await RecoverActiveProgramFromYouTubeAsync();
            await RefreshYouTubeStatusAsync(); _lastStatusRefresh=DateTime.Now;
            RenderPrograms(); RenderConfigPrograms();
        }
        catch (Exception ex)
        {
            _youtube = null; StatusText.Text = "NO CONECTADO"; StatusDot.Fill = FindResource("Red") as Brush;
            MessageBox.Show(GetFriendlyError(ex), "Conexión con YouTube", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { ConnectButton.IsEnabled = true; }
    }

    private async Task LoadPlaylistsAsync()
    {
        if (_youtube == null) return;
        var all = new List<PlaylistInfo>(); string? token = null;
        do
        {
            var req = _youtube.Playlists.List("snippet,status"); req.Mine = true; req.MaxResults = 50; req.PageToken = token;
            var res = await req.ExecuteAsync();
            all.AddRange(res.Items.Select(x => new PlaylistInfo { Id = x.Id, Title = x.Snippet.Title })); token = res.NextPageToken;
        } while (!string.IsNullOrEmpty(token));
        _playlists = all;
        if (string.IsNullOrWhiteSpace(_config.StreamingPlaylistId))
        {
            var p = _playlists.FirstOrDefault(x => string.Equals(x.Title, "streaming", StringComparison.OrdinalIgnoreCase));
            if (p != null) { _config.StreamingPlaylistId = p.Id; _config.StreamingPlaylistName = p.Title; SaveConfig(); }
        }
        else
        {
            var p = _playlists.FirstOrDefault(x => x.Id == _config.StreamingPlaylistId);
            if (p != null) _config.StreamingPlaylistName = p.Title;
        }
        foreach (var program in _config.Programs)
        {
            if (!string.IsNullOrWhiteSpace(program.PlaylistId))
            {
                var p = _playlists.FirstOrDefault(x => x.Id == program.PlaylistId);
                if (p != null) program.PlaylistName = p.Title;
            }
            if (string.IsNullOrWhiteSpace(program.PlaylistId))
            {
                var p = _playlists.FirstOrDefault(x => string.Equals(x.Title, program.Name, StringComparison.OrdinalIgnoreCase));
                if (p != null) { program.PlaylistId = p.Id; program.PlaylistName = p.Title; }
            }
        }
        SaveConfig(); UpdateStreamingUi(); RenderPrograms(); RenderConfigPrograms();
    }

    private void UpdateStreamingUi()
    {
        var found = !string.IsNullOrWhiteSpace(_config.StreamingPlaylistId);
        StreamingPlaylistStatus.Text = found ? $"{_config.StreamingPlaylistName} · OK" : "streaming · no detectada";
        StreamingPlaylistIdText.Text = $"ID: {(_config.StreamingPlaylistId ?? "—")}";
        StreamingPlaylistNameText.Text = $"Nombre: {(_config.StreamingPlaylistName ?? "—")}";
    }

    private async void RefreshPlaylistsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_youtube == null) { MessageBox.Show("Primero conectá YouTube."); return; }
        try { await LoadPlaylistsAsync(); MessageBox.Show($"Playlists encontradas: {_playlists.Count}", "YouTube"); }
        catch (Exception ex) { MessageBox.Show(GetFriendlyError(ex), "Playlists", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void RenderPrograms()
    {
        if (ProgramsPanel == null) return;
        ProgramsPanel.Children.Clear();
        foreach (var program in _config.Programs)
        {
            var card = new Border { Background = (Brush)FindResource("Panel2"), CornerRadius = new CornerRadius(10), Padding = new Thickness(10), Margin = new Thickness(6) };
            var grid = new Grid(); grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(130) }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var imageBorder = new Border { Background = new SolidColorBrush(Color.FromRgb(12,14,18)), CornerRadius = new CornerRadius(7) };
            var img = new System.Windows.Controls.Image { Stretch = Stretch.Uniform };
            SetPreview(img, new TextBlock(), program.ImagePath); imageBorder.Child = img; Grid.SetRow(imageBorder,0); grid.Children.Add(imageBorder);
            var title = new TextBlock { Text = program.Name.ToUpperInvariant(), FontWeight = FontWeights.Bold, Margin = new Thickness(2,8,2,5), TextWrapping = TextWrapping.Wrap, MaxHeight = 38 }; Grid.SetRow(title,1); grid.Children.Add(title);
            var btn = new Button { Content = "SELECCIONAR", Padding = new Thickness(10,7,10,7), Background = (Brush)FindResource("Accent"), Foreground = Brushes.White, BorderThickness = new Thickness(0) }; btn.Click += async (_,_) => await ExecuteProgramAsync(program); Grid.SetRow(btn,2); grid.Children.Add(btn);
            card.Child = grid; ProgramsPanel.Children.Add(card);
        }
    }

    private void RenderConfigPrograms()
    {
        if (ConfigProgramsPanel == null) return;
        ConfigProgramsPanel.Children.Clear();

        foreach (var program in _config.Programs)
        {
            var border = new Border
            {
                Background = (Brush)FindResource("Panel2"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 12)
            };

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var nameBox = new TextBox
            {
                Text = program.Name,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 0, 0, 10),
                Background = new SolidColorBrush(Color.FromRgb(12, 14, 18)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(52, 58, 70)),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(nameBox, 0);
            root.Children.Add(nameBox);

            var imageRow = new Grid();
            imageRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            imageRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var previewBorder = new Border
            {
                Width = 138, Height = 78,
                Background = new SolidColorBrush(Color.FromRgb(12, 14, 18)),
                CornerRadius = new CornerRadius(7)
            };
            var preview = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(4) };
            SetPreview(preview, null, program.ImagePath);
            previewBorder.Child = preview;
            Grid.SetColumn(previewBorder, 0);
            imageRow.Children.Add(previewBorder);

            var imageBtn = new Button
            {
                Content = "PORTADA",
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(12, 0, 0, 0),
                Background = (Brush)FindResource("Accent"),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            imageBtn.Click += (_, _) =>
            {
                ChooseProgramImage(program);
                SetPreview(preview, null, program.ImagePath);
            };
            Grid.SetColumn(imageBtn, 1);
            imageRow.Children.Add(imageBtn);

            Grid.SetRow(imageRow, 1);
            root.Children.Add(imageRow);

            var settings = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            settings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            settings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            settings.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var playlistLabel = new TextBlock
            {
                Text = "PLAYLIST",
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(playlistLabel, 0);
            settings.Children.Add(playlistLabel);

            var playlist = new ComboBox
            {
                ItemsSource = _playlists,
                DisplayMemberPath = "Title",
                SelectedValuePath = "Id",
                MinWidth = 260,
                Padding = new Thickness(6)
            };
            if (!string.IsNullOrWhiteSpace(program.PlaylistId))
                playlist.SelectedValue = program.PlaylistId;
            Grid.SetColumn(playlist, 1);
            settings.Children.Add(playlist);

            var save = new Button
            {
                Content = "GUARDAR",
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(12, 0, 0, 0),
                Background = (Brush)FindResource("Accent"),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(save, 2);
            settings.Children.Add(save);

            var keyRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var keyLabel = new TextBlock
            {
                Text = "CLAVE DE STREAM",
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(keyLabel, 0);
            keyRow.Children.Add(keyLabel);

            var keyPanel = new Grid();
            keyPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            keyPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var keyBox = new PasswordBox
            {
                Password = program.StreamKey ?? "",
                Padding = new Thickness(8),
                Background = new SolidColorBrush(Color.FromRgb(12, 14, 18)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(52, 58, 70))
            };
            Grid.SetColumn(keyBox, 0);
            keyPanel.Children.Add(keyBox);

            var keyVisible = new TextBox
            {
                Text = program.StreamKey ?? "",
                Padding = new Thickness(8),
                Background = new SolidColorBrush(Color.FromRgb(12, 14, 18)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(52, 58, 70)),
                Visibility = Visibility.Collapsed
            };
            Grid.SetColumn(keyVisible, 0);
            keyPanel.Children.Add(keyVisible);

            var eye = new Button
            {
                Content = "👁",
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(8, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(42, 47, 56)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                ToolTip = "Mostrar / ocultar clave"
            };
            Grid.SetColumn(eye, 1);
            keyPanel.Children.Add(eye);

            eye.Click += (_, _) =>
            {
                if (keyBox.Visibility == Visibility.Visible)
                {
                    keyVisible.Text = keyBox.Password;
                    keyBox.Visibility = Visibility.Collapsed;
                    keyVisible.Visibility = Visibility.Visible;
                }
                else
                {
                    keyBox.Password = keyVisible.Text;
                    keyVisible.Visibility = Visibility.Collapsed;
                    keyBox.Visibility = Visibility.Visible;
                }
            };

            Grid.SetColumn(keyPanel, 1);
            keyRow.Children.Add(keyPanel);

            save.Click += (_, _) =>
            {
                var newName = nameBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(newName))
                {
                    MessageBox.Show("Ingresá un nombre para el programa.", "Configuración", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (_config.Programs.Any(p => !ReferenceEquals(p, program) &&
                    string.Equals(p.Name, newName, StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show("Ya existe otro programa con ese nombre.", "Configuración", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var oldName = program.Name;
                if (!string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase))
                {
                    _config.RemovedPrograms ??= new List<string>();
                    if (DefaultPrograms.Contains(oldName, StringComparer.OrdinalIgnoreCase) &&
                        !_config.RemovedPrograms.Contains(oldName, StringComparer.OrdinalIgnoreCase))
                        _config.RemovedPrograms.Add(oldName);

                    _config.RemovedPrograms.RemoveAll(n => string.Equals(n, newName, StringComparison.OrdinalIgnoreCase));
                    program.Name = newName;
                }

                var selected = playlist.SelectedItem as PlaylistInfo;
                if (selected != null)
                {
                    program.PlaylistId = selected.Id;
                    program.PlaylistName = selected.Title;
                }
                program.StreamKey = keyBox.Visibility == Visibility.Visible ? keyBox.Password : keyVisible.Text;
                SaveConfig();
                RenderPrograms();
                RenderConfigPrograms();
                MessageBox.Show($"Configuración guardada para {program.Name}. La playlist conserva su vinculación por ID.", "V2", MessageBoxButton.OK, MessageBoxImage.Information);
            };

            Grid.SetRow(settings, 2);
            root.Children.Add(settings);
            Grid.SetRow(keyRow, 3);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.Children.Add(keyRow);

            var delete = new Button
            {
                Content = "BORRAR PROGRAMA",
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 12, 0, 0),
                Background = (Brush)FindResource("Red"),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            delete.Click += (_, _) =>
            {
                if (_config.ActiveTransmission != null &&
                    string.Equals(_config.ActiveTransmission.ProgramName, program.Name, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show("No podés borrar un programa que tiene una transmisión activa. Finalizá primero el directo.", "Borrar programa", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (MessageBox.Show($"¿Dar de baja el programa \"{program.Name}\"?\n\nSe quitará de esta aplicación. No se borrará su playlist ni ningún video de YouTube.",
                    "Confirmar baja", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;

                _config.Programs.Remove(program);
                if (DefaultPrograms.Contains(program.Name, StringComparer.OrdinalIgnoreCase) &&
                    !_config.RemovedPrograms.Contains(program.Name, StringComparer.OrdinalIgnoreCase))
                    _config.RemovedPrograms.Add(program.Name);

                SaveConfig();
                RenderPrograms();
                RenderConfigPrograms();
            };
            Grid.SetRow(delete, 4);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.Children.Add(delete);

            border.Child = root;
            ConfigProgramsPanel.Children.Add(border);
        }
    }

    private void ChooseProgramImage(ProgramModel program)
    {
        var dlg = new OpenFileDialog { Title = $"Portada de {program.Name}", Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.gif", CheckFileExists = true };
        if (dlg.ShowDialog() == true) { program.ImagePath = dlg.FileName; SaveConfig(); RenderPrograms(); }
    }

    private async void AddProgramButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = "Agregar programa",
            Width = 560,
            Height = 430,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (Brush)FindResource("Panel"),
            Foreground = (Brush)FindResource("Text")
        };

        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "NOMBRE DEL PROGRAMA", FontWeight = FontWeights.Bold });
        var nameBox = new TextBox { Margin = new Thickness(0, 6, 0, 12), Padding = new Thickness(8) };
        panel.Children.Add(nameBox);

        panel.Children.Add(new TextBlock { Text = "PORTADA", FontWeight = FontWeights.Bold });
        var pathBox = new TextBox
        {
            Text = "Arrastrá una imagen o seleccioná",
            IsReadOnly = true,
            AllowDrop = true,
            Padding = new Thickness(8),
            Margin = new Thickness(0, 6, 0, 8)
        };
        pathBox.Drop += (_, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var file = (e.Data.GetData(DataFormats.FileDrop) as string[])?.FirstOrDefault(IsSupportedImage);
                if (file != null) pathBox.Text = file;
            }
        };
        pathBox.DragOver += ImageDragOver;
        var choose = new Button
        {
            Content = "SELECCIONAR IMAGEN",
            Padding = new Thickness(10),
            Background = (Brush)FindResource("Panel2"),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        choose.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.gif" };
            if (dialog.ShowDialog() == true) pathBox.Text = dialog.FileName;
        };
        panel.Children.Add(pathBox);
        panel.Children.Add(choose);

        panel.Children.Add(new TextBlock { Text = "CLAVE DE TRANSMISIÓN", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 12, 0, 0) });
        var keyBox = new PasswordBox { Padding = new Thickness(8), Margin = new Thickness(0, 6, 0, 10) };
        panel.Children.Add(keyBox);

        panel.Children.Add(new TextBlock { Text = "PLAYLIST DEL PROGRAMA", FontWeight = FontWeights.Bold });
        var playlistBox = new ComboBox
        {
            ItemsSource = _playlists.ToList(),
            DisplayMemberPath = "Title",
            SelectedValuePath = "Id",
            Margin = new Thickness(0, 6, 0, 6),
            Padding = new Thickness(5)
        };
        var searchRow = new DockPanel { LastChildFill = true };
        var searchPlaylist = new Button
        {
            Content = "BUSCAR PLAYLIST",
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 0, 0, 8),
            Background = (Brush)FindResource("Panel2"),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0)
        };
        searchPlaylist.Click += async (_, _) =>
        {
            if (_youtube == null)
            {
                MessageBox.Show("Primero conectá YouTube para buscar las playlists de tu canal.", "YouTube", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            searchPlaylist.IsEnabled = false;
            searchPlaylist.Content = "BUSCANDO...";
            try
            {
                await LoadPlaylistsAsync();
                playlistBox.ItemsSource = _playlists.ToList();

                var programName = nameBox.Text.Trim();
                var match = _playlists.FirstOrDefault(p =>
                    string.Equals(p.Title, programName, StringComparison.OrdinalIgnoreCase));

                if (match != null)
                {
                    playlistBox.SelectedValue = match.Id;
                    MessageBox.Show($"Playlist encontrada y seleccionada:\n{match.Title}", "YouTube", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(
                        $"Se actualizaron {_playlists.Count} playlists del canal, pero no hay una con el nombre exacto \"{programName}\".\n\nPodés elegir la playlist correspondiente en la lista.",
                        "Buscar playlist", MessageBoxButton.OK, MessageBoxImage.Information);
                    playlistBox.IsDropDownOpen = true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(GetFriendlyError(ex), "No se pudieron buscar las playlists", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                searchPlaylist.IsEnabled = true;
                searchPlaylist.Content = "BUSCAR PLAYLIST";
            }
        };
        DockPanel.SetDock(searchPlaylist, Dock.Right);
        searchRow.Children.Add(searchPlaylist);
        searchRow.Children.Add(playlistBox);
        panel.Children.Add(searchRow);
        panel.Children.Add(new TextBlock
        {
            Text = "Buscá las playlists de tu canal y asociá la correspondiente a este programa.",
            Foreground = (Brush)FindResource("Muted"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });

        var add = new Button
        {
            Content = "ACEPTAR",
            Padding = new Thickness(14, 9, 14, 9),
            Background = (Brush)FindResource("Accent"),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        add.Click += (_, _) =>
        {
            var programName = nameBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(programName))
            {
                MessageBox.Show("Ingresá un nombre para el programa.", "Agregar programa", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (_config.Programs.Any(p => string.Equals(p.Name, programName, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show("Ese programa ya existe.", "Agregar programa", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (playlistBox.SelectedItem is not PlaylistInfo selectedPlaylist)
            {
                MessageBox.Show("Buscá y seleccioná la playlist de YouTube correspondiente antes de aceptar.", "Falta la playlist", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var program = new ProgramModel
            {
                Name = programName,
                ImagePath = pathBox.Text.StartsWith("Arrastrá") ? "" : pathBox.Text,
                StreamKey = keyBox.Password,
                PlaylistId = selectedPlaylist.Id,
                PlaylistName = selectedPlaylist.Title
            };
            _config.Programs.Add(program);
            SaveConfig();
            RenderPrograms();
            RenderConfigPrograms();
            win.Close();
        };
        panel.Children.Add(add);
        win.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        win.ShowDialog();
    }

    private async Task ExecuteProgramAsync(ProgramModel program)
    {
        if (_youtube == null) { MessageBox.Show("Primero conectá YouTube."); return; }
        if (_config.ActiveTransmission != null && !string.IsNullOrWhiteSpace(_config.ActiveTransmission.BroadcastId))
        {
            MessageBox.Show("Ya hay un programa activo. Finalizalo desde el recuadro de TRANSMISIÓN ACTIVA antes de iniciar otro.", "V2", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(program.ImagePath) || !File.Exists(program.ImagePath)) { MessageBox.Show($"No está configurada la portada de {program.Name}.","V2",MessageBoxButton.OK,MessageBoxImage.Warning); return; }
        if (string.IsNullOrWhiteSpace(program.PlaylistId)) { MessageBox.Show($"No está configurada la playlist de {program.Name}.","V2",MessageBoxButton.OK,MessageBoxImage.Warning); return; }
        if (string.IsNullOrWhiteSpace(_config.StreamingPlaylistId)) { MessageBox.Show("No está detectada la playlist general 'streaming'. Conectá YouTube y actualizá las playlists.","V2",MessageBoxButton.OK,MessageBoxImage.Warning); return; }
        if (string.IsNullOrWhiteSpace(program.StreamKey)) { MessageBox.Show($"No está configurada la clave de transmisión de {program.Name}.","V2",MessageBoxButton.OK,MessageBoxImage.Warning); return; }
        var nameUpper=program.Name.ToUpperInvariant(); var date=DateTime.Now.ToString("yyyy-MM-dd"); var generalTitle=$"🔴 EN VIVO | {program.Name} en El Litoral Radio"; var eventTitle=$"{nameUpper} - {date}";
        try
        {
            _busy=true; TabV2.IsEnabled=false; FinalizeButton.IsEnabled=false;
            await UpdateGeneralTitleAndThumbnailAsync(generalTitle, program.ImagePath);
            var broadcast = await CreateUnlistedBroadcastAsync(eventTitle);
            var streamId = await FindStreamIdByKeyAsync(program.StreamKey);
            await BindBroadcastToStreamAsync(broadcast.Id, streamId);
            await SetThumbnailAsync(broadcast.Id, program.ImagePath);
            await AddToPlaylistAsync(program.PlaylistId, broadcast.Id);
            await AddToPlaylistAsync(_config.StreamingPlaylistId, broadcast.Id);
            _config.ActiveTransmission = new ActiveTransmissionModel { ProgramName=program.Name, BroadcastId=broadcast.Id, EventTitle=eventTitle, GeneralTitle=generalTitle, ImagePath=program.ImagePath, Url=$"https://www.youtube.com/watch?v={broadcast.Id}" };
            SaveConfig(); RenderActiveTransmission(); await RefreshYouTubeStatusAsync();
            MessageBox.Show($"DIRECTO CREADO\n\n{eventTitle}\n\nID: {broadcast.Id}\n\nAgregado a:\n• {program.PlaylistName}\n• {_config.StreamingPlaylistName}","V2 · Programa preparado",MessageBoxButton.OK,MessageBoxImage.Information);
        }
        catch(Exception ex) { MessageBox.Show(GetFriendlyError(ex),"V2 · Error",MessageBoxButton.OK,MessageBoxImage.Error); }
        finally { _busy=false; TabV2.IsEnabled=true; RenderActiveTransmission(); }
    }

    private async Task UpdateGeneralTitleAndThumbnailAsync(string title,string imagePath)
    {
        if (_youtube == null) throw new InvalidOperationException("YouTube no está conectado.");
        var get=_youtube.Videos.List("snippet"); get.Id=_config.GeneralVideoId; var data=await get.ExecuteAsync(); if(data.Items.Count==0) throw new InvalidOperationException("No se encontró el directo general.");
        var s=data.Items[0].Snippet; s.Title=title; var update=new Video { Id=_config.GeneralVideoId, Snippet=s }; await _youtube.Videos.Update(update,"snippet").ExecuteAsync();
        await SetThumbnailAsync(_config.GeneralVideoId,imagePath);
    }

    private async Task<LiveBroadcast> CreateUnlistedBroadcastAsync(string title)
    {
        if (_youtube == null) throw new InvalidOperationException("YouTube no está conectado.");
        var start=DateTime.UtcNow.AddMinutes(10);
        var broadcast=new LiveBroadcast
        {
            Snippet=new LiveBroadcastSnippet { Title=title, ScheduledStartTime=start },
            Status=new LiveBroadcastStatus { PrivacyStatus="unlisted" },
            ContentDetails=new LiveBroadcastContentDetails { EnableAutoStart=true, EnableAutoStop=false, EnableDvr=true, RecordFromStart=true, EnableEmbed=true }
        };
        var req=_youtube.LiveBroadcasts.Insert(broadcast,"snippet,status,contentDetails");
        var result=await req.ExecuteAsync(); return result;
    }

    private async Task SetThumbnailAsync(string id,string path)
    {
        if (_youtube == null) throw new InvalidOperationException("YouTube no está conectado.");
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read); var req=_youtube.Thumbnails.Set(id,stream,GetMimeType(path)); var result=await req.UploadAsync(); if(result.Status==Google.Apis.Upload.UploadStatus.Failed) throw result.Exception ?? new InvalidOperationException("No se pudo subir la miniatura.");
    }

    private async Task<string> FindStreamIdByKeyAsync(string streamKey)
    {
        if (_youtube == null) throw new InvalidOperationException("YouTube no está conectado.");
        var normalized = streamKey.Trim();
        string? token = null;
        do
        {
            var req = _youtube.LiveStreams.List("id,snippet,cdn,contentDetails");
            req.Mine = true; req.MaxResults = 50; req.PageToken = token;
            var res = await req.ExecuteAsync();
            var match = res.Items.FirstOrDefault(x => string.Equals(x.Cdn?.IngestionInfo?.StreamName?.Trim(), normalized, StringComparison.Ordinal));
            if (match != null) return match.Id;
            token = res.NextPageToken;
        } while (!string.IsNullOrWhiteSpace(token));
        throw new InvalidOperationException("No encontré en YouTube una transmisión que coincida con la clave configurada para este programa. Revisá la clave en Configuración.");
    }

    private async Task BindBroadcastToStreamAsync(string broadcastId, string streamId)
    {
        if (_youtube == null) throw new InvalidOperationException("YouTube no está conectado.");
        var req = _youtube.LiveBroadcasts.Bind(broadcastId, "id,contentDetails");
        req.StreamId = streamId;
        await req.ExecuteAsync();
    }

    private async Task AddToPlaylistAsync(string playlistId,string videoId)
    {
        if (_youtube == null) throw new InvalidOperationException("YouTube no está conectado.");
        var item=new PlaylistItem { Snippet=new PlaylistItemSnippet { PlaylistId=playlistId, ResourceId=new ResourceId { Kind="youtube#video", VideoId=videoId } } };
        await _youtube.PlaylistItems.Insert(item,"snippet").ExecuteAsync();
    }

    private async void NowButton_Click(object sender,RoutedEventArgs e)
    {
        if(_youtube==null){MessageBox.Show("Primero conectá YouTube.");return;} if(!ValidateConfig(true))return; SaveConfig();
        var menu=new Window{Title="Actualizar ahora",Width=330,Height=180,WindowStartupLocation=WindowStartupLocation.CenterOwner,Owner=this,Background=(Brush)FindResource("Panel"),Foreground=(Brush)FindResource("Text")}; var panel=new StackPanel{Margin=new Thickness(18)}; panel.Children.Add(new TextBlock{Text="¿Qué portada querés publicar?",FontSize=16,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,14)}); var b1=new Button{Content="PORTADA 1",Padding=new Thickness(10),Margin=new Thickness(0,0,0,8)}; var b2=new Button{Content="PORTADA 2",Padding=new Thickness(10)}; b1.Click+=async(_,_)=>{menu.Close();await PublishAsync(1,true);}; b2.Click+=async(_,_)=>{menu.Close();await PublishAsync(2,true);}; panel.Children.Add(b1);panel.Children.Add(b2);menu.Content=panel;menu.ShowDialog();
    }

    private async void Timer_Tick(object? sender,EventArgs e)
    {
        DateText.Text=DateTime.Now.ToString("dd/MM/yyyy HH:mm"); if(_youtube==null||_busy)return; if(!ValidateConfig(false))return; var now=DateTime.Now; await CheckSlotAsync(1,_config.Time1,now); await CheckSlotAsync(2,_config.Time2,now); if((now-_lastStatusRefresh).TotalMinutes>=5){ _lastStatusRefresh=now; await RefreshYouTubeStatusAsync(); } UpdateScheduleUi();
    }
    private async Task CheckSlotAsync(int slot,string timeText,DateTime now){if(!TimeSpan.TryParseExact(timeText,@"hh\:mm",null,out var target))return;if(now.Hour!=target.Hours||now.Minute!=target.Minutes)return;if(_lastSuccess.TryGetValue(slot,out var d)&&d==DateOnly.FromDateTime(now))return;if(_lastAttempt.TryGetValue(slot,out var a)&&(now-a).TotalSeconds<45)return;_lastAttempt[slot]=now;await PublishAsync(slot,false);}
    private async Task PublishAsync(int slot,bool manual)
    {
        if(_youtube==null)return;var path=slot==1?_config.Image1:_config.Image2;if(string.IsNullOrWhiteSpace(path)||!File.Exists(path)){if(manual)MessageBox.Show($"No hay una imagen válida para la portada {slot}.");return;}try{_busy=true;ScheduleStatus.Text=manual?"ACTUALIZANDO PORTADA + TÍTULO...":$"ACTUALIZANDO PORTADA {slot} + TÍTULO...";var title=string.IsNullOrWhiteSpace(_config.GeneralTitle)?"# 🔴 EN VIVO | CÁMARAS Y NOTICIAS DE CORRIENTES CAPITAL - 24 HORAS":_config.GeneralTitle;await UpdateGeneralTitleAndThumbnailAsync(title,path);_lastSuccess[slot]=DateOnly.FromDateTime(DateTime.Now);LastStatus.Text=$"Última actualización: {DateTime.Now:dd/MM/yyyy HH:mm:ss} · Portada {slot} + título";ScheduleStatus.Text="PROGRAMADOR ACTIVO";}catch(Exception ex){ScheduleStatus.Text="ERROR DE ACTUALIZACIÓN";LastStatus.Text=$"Error: {GetFriendlyError(ex)}";if(manual)MessageBox.Show(GetFriendlyError(ex),"YouTube",MessageBoxButton.OK,MessageBoxImage.Error);}finally{_busy=false; _=RefreshYouTubeStatusAsync();}
    }
    private void UpdateScheduleUi(){if(_youtube!=null)ScheduleStatus.Text="PROGRAMADOR ACTIVO";var now=DateTime.Now;var candidates=new List<(DateTime dt,int slot)>();foreach(var (text,slot) in new[]{(_config.Time1,1),(_config.Time2,2)}){if(TimeSpan.TryParseExact(text,@"hh\:mm",null,out var t)){var dt=now.Date.Add(t);if(dt<=now)dt=dt.AddDays(1);candidates.Add((dt,slot));}}if(candidates.Count>0){var next=candidates.OrderBy(x=>x.dt).First();NextStatus.Text=$"Próxima actualización: {next.dt:dd/MM HH:mm} · Portada {next.slot}";}}
    private static string GetMimeType(string path)=>Path.GetExtension(path).ToLowerInvariant() switch{ ".jpg" or ".jpeg"=>"image/jpeg", ".png"=>"image/png", ".gif"=>"image/gif", _=>"application/octet-stream"};
    private static string GetFriendlyError(Exception ex){if(ex is Google.GoogleApiException gex){var reason=gex.Error?.Errors?.FirstOrDefault()?.Reason;var detail=gex.Error?.Errors?.FirstOrDefault()?.Message;var msg=gex.Error?.Message;if(reason=="videoNotFound")return"YouTube no encontró el video/directo indicado.";if(reason=="invalidImage")return"YouTube rechazó la imagen. Usá JPG o PNG y menos de 2 MB.";if(reason=="insufficientPermissions")return$"YouTube rechazó la operación por permisos: {detail??msg}";if(gex.HttpStatusCode==System.Net.HttpStatusCode.Forbidden)return$"YouTube devolvió 403: {detail??msg}";return$"YouTube devolvió {(int)gex.HttpStatusCode}: {detail??msg??gex.Message}";}return ex.Message;}
}

public sealed class ConfigModel
{
    public string GeneralVideoId { get; set; } = "kOZ9w9H6SAE";
    public List<string> RemovedPrograms { get; set; } = new();
    public string Image1 {get;set;}=""; public string Time1 {get;set;}="08:00"; public string Image2 {get;set;}=""; public string Time2 {get;set;}="18:00";
    public string? StreamingPlaylistId {get;set;} public string? StreamingPlaylistName {get;set;}
    public ActiveTransmissionModel? ActiveTransmission {get;set;}
    public ActiveTransmissionModel? LastPublicTransmission {get;set;}
    public string GeneralTitle {get;set;}="# 🔴 EN VIVO | CÁMARAS Y NOTICIAS DE CORRIENTES CAPITAL - 24 HORAS"; public string GeneralThumbnailUrl {get;set;}="";
    public List<ProgramModel> Programs {get;set;}=new();
}
public sealed class ProgramModel { public string Name {get;set;}=""; public string ImagePath {get;set;}=""; public string? PlaylistId {get;set;} public string? PlaylistName {get;set;} public string? StreamKey {get;set;} }
public sealed class ActiveTransmissionModel { public string ProgramName {get;set;}=""; public string BroadcastId {get;set;}=""; public string EventTitle {get;set;}=""; public string GeneralTitle {get;set;}=""; public string ImagePath {get;set;}=""; public string Url {get;set;}=""; }
public sealed class PlaylistInfo { public string Id {get;set;}=""; public string Title {get;set;}=""; public override string ToString()=>Title;
}
