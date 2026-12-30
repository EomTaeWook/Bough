using Avalonia;
using Dignus.Log;
using Dignus.Log.Model;
using System;
using System.IO;
using System.Globalization;
using Bough.App.Infrastructure.Updates;
using Bough.App.Localization;
using Bough.App.Persistence;
using Dignus.DependencyInjection;
using Dignus.DependencyInjection.Extensions;

namespace Bough.App
{
    internal static class Program
    {
        internal static string UpdateStartupErrorCode { get; private set; }
        internal static string UpdateCleanupDirectory { get; private set; }
        internal static int UpdateCleanupHelperPid { get; private set; }

        [STAThread]
        public static void Main(string[] args)
        {
            // Updater helper runs from a temporary copy of the same published single executable.
            // It does not initialize Avalonia, Git services, or the logger. It reads the language only to report a failure.
            if (args.Length > 0)
            {
                if (args[0] == "--bough-update-helper")
                {
                    if (args.Length != 2)
                    {
                        Environment.ExitCode = 1;
                        return;
                    }
                    ServiceContainer updateServices = new();
                    App.RegisterApplicationUpdateServices(updateServices);
                    IServiceProvider updateProvider = updateServices.Build();
                    ApplicationUpdateInstaller installer = updateProvider.GetService<ApplicationUpdateInstaller>();
                    Environment.ExitCode = installer.RunHelperAsync(args[1]).GetAwaiter().GetResult();
                    if (installer.UnreportedFailure != null)
                    {
                        installer.ShowFailure(GetUpdateFailureText(installer.UnreportedFailure));
                    }
                    return;
                }
                if (args[0] == "--bough-update-cleanup")
                {
                    if (args.Length >= 3)
                    {
                        if (int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out int helperPid))
                        {
                            UpdateCleanupDirectory = args[1];
                            UpdateCleanupHelperPid = helperPid;
                        }
                    }
                    if (args.Length == 4)
                    {
                        // Only locally generated stable failure codes are accepted as startup input.
                        if (args[3] == "AppUpdateCoreReplaceFailed" || args[3] == "AppUpdateLaunchFailed" || args[3] == "AppUpdateCorePrepareFailed")
                        {
                            UpdateStartupErrorCode = args[3];
                        }
                    }
                    args = Array.Empty<string>();
                }
            }
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            if (Application.Current is App app)
            {
                // UI lifetime has finished; disk authorization work does not block UI input.
                app.CompleteUpdateShutdownAsync().GetAwaiter().GetResult();
            }
        }

        private static string GetUpdateFailureText(ApplicationUpdateException failure)
        {
            TemplateDataLoader templateDataLoader = new();
            templateDataLoader.Load();
            StringHelper strings = new(new StringLanguageSelection(new LanguageSettingsStore().SelectedLanguage));
            return new GitErrorLocalizer(strings).GetDisplayMessage(failure);
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            Environment.CurrentDirectory = AppContext.BaseDirectory;
            LogBuilder.Configuration(LoadLogConfiguration()).Build();
            TemplateDataLoader templateDataLoader = new();
            templateDataLoader.Load();

            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();
        }

        private static LogConfiguration LoadLogConfiguration()
        {
#if DEBUG
            string developmentConfig = Path.Combine(AppContext.BaseDirectory, "DignusLog.config");
            if (File.Exists(developmentConfig))
            {
                return LogConfigXmlReader.Load(developmentConfig);
            }
#endif
            // Dignus accepts a file path; this temporary file is only packaged input.
            string temporaryConfig = Path.GetTempFileName();
            try
            {
                using (Stream resource = PackagedResources.Open("Bough.DignusLog.config"))
                using (FileStream output = File.OpenWrite(temporaryConfig))
                {
                    resource.CopyTo(output);
                }
                return LogConfigXmlReader.Load(temporaryConfig);
            }
            finally
            {
                File.Delete(temporaryConfig);
            }
        }

        private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs eventArgs)
        {
            Exception exception = eventArgs.ExceptionObject as Exception;
            if (exception == null)
            {
                LogHelper.Error($"Unhandled non-exception object. value:{eventArgs.ExceptionObject}");
                return;
            }

            LogHelper.Error(exception);
        }
    }
}
