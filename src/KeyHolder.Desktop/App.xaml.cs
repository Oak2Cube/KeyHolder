using System.Windows;
using KeyHolder.Cryptography;
using KeyHolder.Desktop.Services;
using KeyHolder.Desktop.ViewModels;
using KeyHolder.Domain.Entries;
using KeyHolder.Domain.Locking;
using KeyHolder.Domain.Security;
using KeyHolder.Domain.Tags;
using KeyHolder.Infrastructure.FakeData;
using KeyHolder.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace KeyHolder.Desktop;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var services = new ServiceCollection();
            ConfigureServices(services, VaultPaths.Default());

            _serviceProvider = services.BuildServiceProvider(
                new ServiceProviderOptions
                {
                    ValidateOnBuild = true,
                    ValidateScopes = true,
                });

            // Prepare the database before any window can use it. The old plaintext Milestone 1 file is deleted;
            // the demo entries are added after the vault is created (see LockedViewModel).
            _ = LegacyPlainVaultCleanup.Run(_serviceProvider.GetRequiredService<VaultPaths>());
            _serviceProvider.GetRequiredService<SchemaMigrator>().Migrate();

            _serviceProvider.GetRequiredService<IdleActivityMonitor>().Start();
            _serviceProvider.GetRequiredService<SessionLockMonitor>().Start();

            _serviceProvider.GetRequiredService<MainWindow>().Show();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            MessageBox.Show(
                $"KeyHolder could not start:{Environment.NewLine}{Environment.NewLine}{exception.Message}",
                "KeyHolder",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Disposing the provider also disposes the monitors and clears the app's clipboard value.
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }

    internal static void ConfigureServices(IServiceCollection services, VaultPaths paths)
    {
        // Domain and cryptography.
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton(sp => new VaultLockPolicy(sp.GetRequiredService<IClock>()));
        services.AddSingleton<IPasswordGenerator, PasswordGenerator>();

        // Infrastructure: the master-password session owns the unlocked keys, and one SQLite repository
        // (which needs those keys) serves all the storage interfaces.
        services.AddSingleton(paths);
        services.AddSingleton<SqliteConnectionFactory>();
        services.AddSingleton<SchemaMigrator>();
        services.AddSingleton<VaultSession>();
        services.AddSingleton<IVaultSession>(sp => sp.GetRequiredService<VaultSession>());
        services.AddSingleton<SqliteEntryRepository>();
        services.AddSingleton<IEntryRepository>(sp => sp.GetRequiredService<SqliteEntryRepository>());
        services.AddSingleton<ITagColorStore>(sp => sp.GetRequiredService<SqliteEntryRepository>());
        services.AddSingleton<IVaultStateStore>(sp => sp.GetRequiredService<SqliteEntryRepository>());
        services.AddSingleton<IFakeDataStore>(sp => sp.GetRequiredService<SqliteEntryRepository>());
        services.AddSingleton<FakeDataSeeder>();

        // Desktop services.
        services.AddSingleton<IClipboardService, WindowsClipboardService>();
        services.AddSingleton<IDialogService, WpfDialogService>();
        services.AddSingleton<IdleActivityMonitor>();
        services.AddSingleton<SessionLockMonitor>();

        // View models and window.
        services.AddSingleton<IForegroundWindowService, WindowsForegroundWindowService>();
        services.AddSingleton<IProcessIntegrityService, WindowsProcessIntegrityService>();
        services.AddSingleton<IKeyboardInputService, WindowsKeyboardInputService>();
        services.AddSingleton<IAppWindowController, WpfAppWindowController>();
        services.AddSingleton<IDelayService, TaskDelayService>();
        services.AddSingleton<IAutoTypeService, AutoTypeService>();
        services.AddSingleton<SecretViewModel>();
        services.AddSingleton<LockedViewModel>();
        services.AddSingleton<VaultViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<MainWindow>();
    }
}
