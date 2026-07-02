using CommunityToolkit.Maui;
using Microsoft.Extensions.Logging;
using Roomi.Core.Services;
using Roomi.Data.Firebase;
using Roomi.Data.Services;
using Roomi.Services.Firebase;
using Roomi.Services.GameRules;
using Roomi.Services.Tournaments;
using Roomi.Presentation.Admin.Dashboard.ViewModels;
using Roomi.Presentation.Admin.Dashboard.Views;
using Roomi.Presentation.Admin.GamesCrud.ViewModels;
using Roomi.Presentation.Admin.GamesCrud.Views;
using Roomi.Presentation.Admin.MatchesCrud.ViewModels;
using Roomi.Presentation.Admin.MatchesCrud.Views;
using Roomi.Presentation.Admin.Reports.ViewModels;
using Roomi.Presentation.Admin.Reports.Views;
using Roomi.Presentation.Admin.TournamentsCrud.ViewModels;
using Roomi.Presentation.Admin.TournamentsCrud.Views;
using Roomi.Presentation.Admin.UsersCrud.ViewModels;
using Roomi.Presentation.Admin.UsersCrud.Views;
using Roomi.Presentation.Auth.ViewModels;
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
using Roomi.Presentation.Player.Achievements.ViewModels;
using Roomi.Presentation.Player.Achievements.Views;
using Roomi.Presentation.Player.Games.ViewModels;
using Roomi.Presentation.Player.Games.Views;
using Roomi.Presentation.Player.Home.ViewModels;
using Roomi.Presentation.Player.Home.Views;
using Roomi.Presentation.Player.Matches.ViewModels;
using Roomi.Presentation.Player.Matches.Views;
using Roomi.Presentation.Player.Notifications.ViewModels;
using Roomi.Presentation.Player.Notifications.Views;
using Roomi.Presentation.Player.Profile.ViewModels;
using Roomi.Presentation.Player.Profile.Views;
using Roomi.Presentation.Player.Ranking.ViewModels;
using Roomi.Presentation.Player.Ranking.Views;
using Roomi.Presentation.Player.Rooms.ViewModels;
using Roomi.Presentation.Player.Rooms.Views;
using Roomi.Presentation.Player.Settings.ViewModels;
using Roomi.Presentation.Player.Settings.Views;
using Roomi.Presentation.Player.Tournaments.ViewModels;
using Roomi.Presentation.Player.Tournaments.Views;
using Roomi.Presentation.Shared.Converters;

namespace Roomi;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit(options =>
            {
                options.SetShouldSuppressExceptionsInConverters(false);
            })
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        RegisterServices(builder.Services);
        RegisterViewModels(builder.Services);
        RegisterViews(builder.Services);

        builder.Services.AddSingleton<AppShell>();
        builder.Services.AddSingleton<App>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    private static void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(20) });

        // Firebase services
        services.AddSingleton<FirestoreService>();
        services.AddSingleton<FirebaseRealtimeService>();
        services.AddSingleton<FirebaseStorageService>();

        // Auth
        services.AddSingleton<IAuthService, FirebaseAuthService>();

        // Data services
        services.AddSingleton<FirestoreUserService>();
        services.AddSingleton<FirestoreGameService>();
        services.AddSingleton<FirestoreMatchService>();
        services.AddSingleton<FirestoreRoomService>();
        services.AddSingleton<FirestoreTournamentService>();
        services.AddSingleton<FirestoreRankingService>();

        // Local/utility services
        services.AddSingleton<ILocalStorageService, LocalStorageService>();
        services.AddSingleton<IConnectivityService, ConnectivityService>();
        services.AddSingleton<OfflineSyncService>();

        // Modular tournament system
        services.AddSingleton<IFirebaseTournamentRepository, FirebaseTournamentRepository>();
        services.AddSingleton<IGameRulesAdapter, GatoRulesAdapter>();
        services.AddSingleton<IGameRulesAdapter, TimbiricheRulesAdapter>();
        services.AddSingleton<IGameRulesAdapter, FlappyBirdRulesAdapter>();
        services.AddSingleton<IGameRulesAdapter, TanksRulesAdapter>();
        services.AddSingleton<IGameRulesAdapter, MemoramaRulesAdapter>();
        services.AddSingleton<IGameRulesAdapter, WordSearchRulesAdapter>();
        services.AddSingleton<IGameRulesAdapter, SudokuRulesAdapter>();
        services.AddSingleton<IGameRulesAdapter, AirHockeyRulesAdapter>();
        services.AddSingleton<IGameRulesAdapter, ChessRulesAdapter>();
        services.AddSingleton<IGameRulesFactory, GameRulesFactory>();
        services.AddSingleton<IRankingService, RankingService>();
        services.AddSingleton<IMatchService, MatchService>();
        services.AddSingleton<ITournamentService, TournamentService>();
    }

    private static void RegisterViewModels(IServiceCollection services)
    {
        // Auth
        services.AddTransient<SplashViewModel>();
        services.AddTransient<OnboardingViewModel>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<RegisterViewModel>();
        services.AddTransient<ForgotPasswordViewModel>();

        // Player tabs (singletons so tab switches don't re-create and re-fetch)
        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<GamesCatalogViewModel>();
        services.AddTransient<GameDetailViewModel>();
        services.AddSingleton<TournamentsViewModel>();
        services.AddSingleton<RankingViewModel>();
        services.AddSingleton<ProfileViewModel>();

        // Rooms & game flow
        services.AddTransient<ModeSelectionViewModel>();
        services.AddTransient<OfflineMatchConfigViewModel>();
        services.AddTransient<OnlineMatchConfigViewModel>();
        services.AddTransient<LobbyViewModel>();
        services.AddTransient<MatchResultViewModel>();
        services.AddTransient<MatchHistoryViewModel>();

        // Tournament
        services.AddTransient<CreateTournamentViewModel>();
        services.AddTransient<TournamentDetailViewModel>();
        services.AddTransient<Roomi.ViewModels.TournamentWorkflowViewModel>();

        // Player extras
        services.AddTransient<AchievementsViewModel>();
        services.AddTransient<NotificationsViewModel>();
        services.AddTransient<SettingsViewModel>();

        // Game ViewModels
        services.AddTransient<TicTacToeViewModel>();
        services.AddTransient<MemoramaViewModel>(sp => new MemoramaViewModel(
            sp.GetRequiredService<FirestoreMatchService>(),
            sp.GetRequiredService<FirestoreRoomService>(),
            sp.GetRequiredService<FirebaseRealtimeService>(),
            sp.GetRequiredService<IAuthService>(),
            sp.GetRequiredService<OfflineSyncService>(),
            sp.GetRequiredService<IConnectivityService>()));
        services.AddTransient<FlappyBirdViewModel>();
        services.AddTransient<TimbiricheViewModel>();
        services.AddTransient<TanksViewModel>();
        services.AddTransient<SudokuViewModel>();
        services.AddTransient<ChessViewModel>();
        services.AddTransient<WordSearchViewModel>();
        services.AddTransient<AirHockeyViewModel>();

        // Admin (Singleton para que tab-switches no recreen VM ni vuelvan a leer
        // Firestore en cada OnAppearing — la app se sentía muy lenta porque cada
        // entrada a un tab disparaba una carga completa de la colección).
        services.AddSingleton<AdminDashboardViewModel>();
        services.AddSingleton<UsersCrudViewModel>();
        services.AddSingleton<GamesCrudViewModel>();
        services.AddSingleton<TournamentsCrudViewModel>();
        services.AddSingleton<MatchesCrudViewModel>();
        services.AddSingleton<ReportsViewModel>();
    }

    private static void RegisterViews(IServiceCollection services)
    {
        // Auth views
        services.AddTransient<SplashPage>();
        services.AddTransient<OnboardingPage>();
        services.AddTransient<WelcomePage>();
        services.AddTransient<LoginPage>();
        services.AddTransient<RegisterPage>();
        services.AddTransient<ForgotPasswordPage>();

        // Player tab views (singletons to match their ViewModels)
        services.AddSingleton<HomePage>();
        services.AddSingleton<GamesCatalogPage>();
        services.AddTransient<GameDetailPage>();
        services.AddSingleton<TournamentsPage>();
        services.AddSingleton<RankingPage>();
        services.AddSingleton<ProfilePage>();

        // Rooms & game flow views
        services.AddTransient<ModeSelectionPage>();
        services.AddTransient<OfflineMatchConfigPage>();
        services.AddTransient<OnlineMatchConfigPage>();
        services.AddTransient<LobbyPage>();
        services.AddTransient<MatchResultPage>();
        services.AddTransient<MatchHistoryPage>();

        // Tournament views
        services.AddTransient<CreateTournamentPage>();
        services.AddTransient<TournamentDetailPage>();

        // Player extra views
        services.AddTransient<EditProfilePage>();
        services.AddTransient<AchievementsPage>();
        services.AddTransient<NotificationsPage>();
        services.AddTransient<SettingsPage>();

        // Game views
        services.AddTransient<TicTacToePage>();
        services.AddTransient<MemoramaPage>();
        services.AddTransient<FlappyBirdPage>();
        services.AddTransient<TimbirichePage>();
        services.AddTransient<TanksPage>();
        services.AddTransient<SudokuPage>();
        services.AddTransient<ChessPage>();
        services.AddTransient<WordSearchPage>();
        services.AddTransient<AirHockeyPage>();

        // Admin views (Singleton, alineadas con sus ViewModels).
        services.AddSingleton<AdminDashboardPage>();
        services.AddSingleton<UsersCrudPage>();
        services.AddSingleton<GamesCrudPage>();
        services.AddSingleton<TournamentsCrudPage>();
        services.AddSingleton<MatchesCrudPage>();
        services.AddSingleton<ReportsPage>();
    }
}
