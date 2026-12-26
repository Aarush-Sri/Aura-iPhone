using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace DesktopBot
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            using (Mutex singleInstance = new Mutex(true, "Local\\HoodieBotDesktopCompanion", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("HoodieBot is already running in your system tray.", "HoodieBot",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string envPath = Path.Combine(baseDir, ".env");
                if (!File.Exists(envPath))
                {
                    DirectoryInfo parentDir = Directory.GetParent(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (parentDir != null)
                    {
                        string parentEnvPath = Path.Combine(parentDir.FullName, ".env");
                        if (File.Exists(parentEnvPath))
                        {
                            envPath = parentEnvPath;
                        }
                    }
                }
                DotEnvLoader.LoadFile(envPath);
                string manifestPath = Path.Combine(baseDir, "sprites.json");
                string configPath = Path.Combine(baseDir, "config.json");

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                try
                {
                    SpriteManifest manifest = ConfigStore.LoadSpriteManifest(manifestPath);
                    BotConfig config = ConfigStore.LoadConfig(configPath);
                    if (config.Scale <= 0 && manifest.defaultScale > 0)
                    {
                        config.Scale = manifest.defaultScale;
                    }

                    using (SpriteEngine spriteEngine = new SpriteEngine(manifest, baseDir))
                    using (CloudAiClient aiClient = new CloudAiClient())
                    using (AuraVoiceClient voiceClient = new AuraVoiceClient())
                    using (AuraAlertClient alertClient = new AuraAlertClient())
                    using (PcmMicStreamer micStreamer = new PcmMicStreamer())
                    using (PcmAudioPlayer audioPlayer = new PcmAudioPlayer())
                    {
                        MainWindow mainWindow = new MainWindow(config, configPath, spriteEngine, aiClient, voiceClient, alertClient, micStreamer, audioPlayer);
                        using (TrayManager trayManager = new TrayManager(mainWindow, spriteEngine, alertClient))
                        {
                            Action shutdownAction = delegate
                            {
                                mainWindow.Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    mainWindow.Close();
                                    app.Shutdown();
                                }));
                            };

                            mainWindow.ExitRequested += shutdownAction;
                            trayManager.ExitRequested += shutdownAction;

                            mainWindow.InitializeHidden();
                            app.Run();
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Failed to start HoodieBot:\n\n" + ex.Message,
                        "HoodieBot Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
        }
    }
}
