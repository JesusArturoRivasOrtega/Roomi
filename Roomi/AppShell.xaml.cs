using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Presentation.Auth.Views;
using Roomi.Presentation.Games.AirHockey;
using Roomi.Presentation.Games.Chess;
using Roomi.Presentation.Games.FlappyBird;
using Roomi.Presentation.Games.Memorama;
using Roomi.Presentation.Games.Sudoku;
using Roomi.Presentation.Games.Tanks;
using Roomi.Presentation.Games.Timbiriche;
using Roomi.Presentation.Games.TicTacToe;
using Roomi.Presentation.Games.WordSearch;
using Roomi.Presentation.Player.Achievements.Views;
using Roomi.Presentation.Player.Games.Views;
using Roomi.Presentation.Player.Matches.Views;
using Roomi.Presentation.Player.Notifications.Views;
using Roomi.Presentation.Player.Profile.Views;
using Roomi.Presentation.Player.Rooms.Views;
using Roomi.Presentation.Player.Settings.Views;
using Roomi.Presentation.Player.Tournaments.Views;

namespace Roomi;

public partial class AppShell : Shell
{
    private readonly IAuthService? _auth;

    public AppShell() : this(null) { }

    public AppShell(IAuthService? auth)
    {
        _auth = auth;
        InitializeComponent();
        ShowAuthArea();
        RegisterRoutes();
        Navigated += OnShellNavigated;
    }

    // Rutas que sólo pueden visitar usuarios NO admin. Cualquier admin que intente
    // aterrizar en una de estas rutas es redirigido al panel admin de inmediato.
    private static readonly HashSet<string> PlayerOnlyRoutes = new()
    {
        "home", "games", "tournaments", "ranking", "profile"
    };

    private bool _redirecting;
    private void OnShellNavigated(object? sender, ShellNavigatedEventArgs e)
    {
        if (_redirecting) return;
        if (_auth is not { IsAuthenticated: true }) return;

        var location = e.Current?.Location?.OriginalString ?? string.Empty;
        var segment = location.Trim('/').Split('/').LastOrDefault() ?? string.Empty;
        if (!PlayerOnlyRoutes.Contains(segment)) return;

        _redirecting = true;
        Dispatcher.Dispatch(async () =>
        {
            try
            {
                // Forzar re-fetch desde Firestore para no quedarnos con caché obsoleto
                // de un usuario que recién fue promovido a admin.
                _auth.InvalidateCachedUser();
                var user = await _auth.GetCurrentUserAsync();
                if (user?.IsAdmin == true)
                {
                    ShowAdminArea();
                    await GoToAsync(AppRoutes.AdminDashboard);
                }
            }
            finally { _redirecting = false; }
        });
    }

    private TabBar? _playerTabBar;
    private TabBar? _adminTabBar;
    private TabBar GetPlayerTabBar() => _playerTabBar ??= PlayerTabBar;
    private TabBar GetAdminTabBar() => _adminTabBar ??= AdminTabBar;

    public void ShowAuthArea()
    {
        // En el arranque dejamos los TabBars en Items para no romper el registro
        // de rutas; sólo los ocultamos y dejamos que Shell pinte SplashContent.
        GetPlayerTabBar().IsVisible = false;
        GetAdminTabBar().IsVisible = false;
    }

    public void ShowPlayerArea()
    {
        var player = GetPlayerTabBar();
        var admin = GetAdminTabBar();
        var alreadyPlayer = Items.Contains(player) && !Items.Contains(admin) && CurrentItem == player;

        if (alreadyPlayer)
        {
            player.IsVisible = true;
            admin.IsVisible = false;
            return;
        }

        if (!Items.Contains(player)) Items.Add(player);
        player.IsVisible = true;
        CurrentItem = player;
        if (player.CurrentItem == null && player.Items.Count > 0)
            player.CurrentItem = player.Items[0];

        // Sacar AdminTabBar después de fijar CurrentItem para evitar que Shell elija otro.
        if (Items.Contains(admin)) Items.Remove(admin);
        admin.IsVisible = false;
    }

    public void ShowAdminArea()
    {
        var player = GetPlayerTabBar();
        var admin = GetAdminTabBar();
        var alreadyAdmin = Items.Contains(admin) && !Items.Contains(player) && CurrentItem == admin;

        if (alreadyAdmin)
        {
            admin.IsVisible = true;
            player.IsVisible = false;
            return;
        }

        // 1) Garantizar que AdminTabBar está en Items y visible.
        if (!Items.Contains(admin)) Items.Add(admin);
        admin.IsVisible = true;

        // 2) Fijar CurrentItem ANTES de sacar PlayerTabBar para que Shell no quede sin item.
        CurrentItem = admin;
        if (admin.CurrentItem == null && admin.Items.Count > 0)
            admin.CurrentItem = admin.Items[0];

        // 3) Sacar PlayerTabBar de Items: Shell no tendrá forma de volver a mostrarlo.
        if (Items.Contains(player)) Items.Remove(player);
        player.IsVisible = false;

        // 4) Doble refresco en el próximo tick por si Shell intentó restaurar el TabBar previo.
    }

    /// <summary>
    /// Lee el usuario actual y aplica el área correcta (admin o player) sin importar
    /// dónde esté Shell ahora. Si es admin, navega también al dashboard.
    /// </summary>
    public async Task ApplyAreaFromUserAsync()
    {
        if (_auth is not { IsAuthenticated: true })
        {
            ShowAuthArea();
            return;
        }

        try
        {
            _auth.InvalidateCachedUser();
            var user = await _auth.GetCurrentUserAsync();
            if (user?.IsAdmin == true)
            {
                ShowAdminArea();
                await GoToAsync(AppRoutes.AdminDashboard);
            }
            else if (user != null)
            {
                ShowPlayerArea();
                await GoToAsync(AppRoutes.Home);
            }
        }
        catch { }
    }

    private static void RegisterRoutes()
    {
        // Auth flow
        Routing.RegisterRoute(AppRoutes.Login, typeof(LoginPage));
        Routing.RegisterRoute(AppRoutes.Register, typeof(RegisterPage));
        Routing.RegisterRoute(AppRoutes.ForgotPassword, typeof(ForgotPasswordPage));

        // Game detail + mode selection
        Routing.RegisterRoute(AppRoutes.GameDetail, typeof(GameDetailPage));
        Routing.RegisterRoute(AppRoutes.ModeSelection, typeof(ModeSelectionPage));
        Routing.RegisterRoute(AppRoutes.OfflineMatchConfig, typeof(OfflineMatchConfigPage));
        Routing.RegisterRoute(AppRoutes.OnlineMatchConfig, typeof(OnlineMatchConfigPage));

        // Room & Lobby
        Routing.RegisterRoute(AppRoutes.Lobby, typeof(LobbyPage));

        // Game screens
        Routing.RegisterRoute(AppRoutes.TicTacToe, typeof(TicTacToePage));
        Routing.RegisterRoute(AppRoutes.Timbiriche, typeof(TimbirichePage));
        Routing.RegisterRoute(AppRoutes.Memorama, typeof(MemoramaPage));
        Routing.RegisterRoute(AppRoutes.FlappyBird, typeof(FlappyBirdPage));
        Routing.RegisterRoute(AppRoutes.Tanks, typeof(TanksPage));
        Routing.RegisterRoute(AppRoutes.Sudoku, typeof(SudokuPage));
        Routing.RegisterRoute(AppRoutes.Chess, typeof(ChessPage));
        Routing.RegisterRoute(AppRoutes.WordSearch, typeof(WordSearchPage));
        Routing.RegisterRoute(AppRoutes.AirHockey, typeof(AirHockeyPage));

        // Match result & history
        Routing.RegisterRoute(AppRoutes.MatchResult, typeof(MatchResultPage));
        Routing.RegisterRoute(AppRoutes.MatchHistory, typeof(MatchHistoryPage));

        // Tournament screens
        Routing.RegisterRoute(AppRoutes.CreateTournament, typeof(CreateTournamentPage));
        Routing.RegisterRoute(AppRoutes.TournamentDetail, typeof(TournamentDetailPage));

        // Player extras
        Routing.RegisterRoute(AppRoutes.EditProfile, typeof(EditProfilePage));
        Routing.RegisterRoute(AppRoutes.Achievements, typeof(AchievementsPage));
        Routing.RegisterRoute(AppRoutes.Notifications, typeof(NotificationsPage));
        Routing.RegisterRoute(AppRoutes.Settings, typeof(SettingsPage));

        // Admin main pages are top-level Shell tabs declared in AppShell.xaml.
    }
}
