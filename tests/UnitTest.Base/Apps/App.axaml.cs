using Avalonia;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Controls;
using Avalonia.Rendering;
using Avalonia.Threading;
using Avalonia.Markup.Xaml;

using System;
using Avalonia.Controls.ApplicationLifetimes;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;

namespace UnitTest.Base.Apps
{
    public class App : Application
    {
        internal static bool ApplicationStarted = false;

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            Debug.Print("OnFrameworkInitializationCompleted Called");

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                Debug.Print("Lifetime is ClassicDesktop");

                var win = new Window();
                win.Loaded += (s, e) => Loaded();

                desktop.MainWindow = win;
            }
            else Loaded();

            base.OnFrameworkInitializationCompleted();
        }

        private void Loaded()
        {
            Debug.Print("MainWindowLoaded");
            ApplicationStarted = true;
        }

        /// <summary>
        /// Starts the Avalonia application of the tests.
        /// <para>
        /// The application is started once per process: <see cref="AppBuilder.Setup"/> can only
        /// be called once, so a second call throws "Setup was already called on one of AppBuilder
        /// instances". The tests that need it derive from <c>UnitTestBase</c>, and every fixture
        /// of an assembly creates an instance of that base class, so the start has to be shared.
        /// </para>
        /// </summary>
        public static IDisposable Start()
        {
            lock (sync)
            {
                if (starter is null)
                {
                    starter = new AppStarter();

                    var th = new Thread(starter.Start);
                    th.Start();
                }
            }

            // The lifetime is shared by every fixture of the process and outlives them, so the
            // returned handle does not shut the application down.
            return SharedDisposable.Instance;
        }

        private static readonly object sync = new();
        private static AppStarter? starter;

        private sealed class SharedDisposable : IDisposable
        {
            public static readonly SharedDisposable Instance = new();

            public void Dispose() { }
        }
    }

    class AppStarter : IDisposable
    {
        ClassicDesktopStyleApplicationLifetime? lifetime;

        public void Start()
        {
            var builder = AppBuilder.Configure<App>();
            builder.UsePlatformDetect();

            var ags = new string[0];

            lifetime = new ClassicDesktopStyleApplicationLifetime()
            {
                Args = ags,
                ShutdownMode = ShutdownMode.OnMainWindowClose
            };
            builder.SetupWithLifetime(lifetime);

            lifetime.Start(ags);
        }

        public void Dispose()
        {
            if (lifetime is null) return;

            try { lifetime.Shutdown(); }
            finally { lifetime.Dispose(); }
        }
    }
}
