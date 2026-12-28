using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Windows;

namespace GeminiDesktopPet
{
    public class Program
    {
        private const string MutexName = "Local\\Antigravity_GeminiDesktopPet_SingleInstance_v1";
        private const string PipeName = "Antigravity_GeminiDesktopPet_IPC_v1";

        [STAThread]
        public static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs ev)
            {
                LogError("UnhandledException: " + (ev.ExceptionObject != null ? ev.ExceptionObject.ToString() : "null"));
            };

            try
            {
                bool createdNew;
                using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
                {
                    if (!createdNew)
                    {
                        // Another instance is already running: hand off live Antigravity session env vars if available!
                        TryForwardSessionToRunningInstance();
                        return;
                    }

                    AntigravityClient client = new AntigravityClient();
                    PetConfig config = PetConfig.Load();
                    PetI18n.SetLanguage(config.Language);

                    Application app = new Application();
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs ev)
                    {
                        LogError("DispatcherUnhandledException: " + ev.Exception.ToString());
                        ev.Handled = true;
                    };

                    PetWindow petWindow = new PetWindow(client, config);
                    StartIpcServer(petWindow);

                    petWindow.Show();
                    app.Run();
                }
            }
            catch (Exception ex)
            {
                LogError("Startup error: " + ex.ToString());
            }
        }

        private static void LogError(string message)
        {
            try
            {
                Console.Error.WriteLine("[GeminiPet] " + message);
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GeminiDesktopPet");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "pet.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + message + Environment.NewLine);
            }
            catch { }
        }

        private static void TryForwardSessionToRunningInstance()
        {
            try
            {
                string lsAddr = Environment.GetEnvironmentVariable("ANTIGRAVITY_LS_ADDRESS") ?? "";
                string csrf = Environment.GetEnvironmentVariable("ANTIGRAVITY_CSRF_TOKEN") ?? "";
                string appData = Environment.GetEnvironmentVariable("ANTIGRAVITY_APP_DATA_DIR") ?? "";
                string agentApi = Environment.GetEnvironmentVariable("ANTIGRAVITY_AGENTAPI_EXE") ?? "";

                Dictionary<string, string> msg = new Dictionary<string, string>();
                msg["lsAddress"] = lsAddr;
                msg["csrfToken"] = csrf;
                msg["appDataDir"] = appData;
                msg["agentApiExe"] = agentApi;

                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(msg);

                using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    pipe.Connect(1500);
                    byte[] data = Encoding.UTF8.GetBytes(json);
                    pipe.Write(data, 0, data.Length);
                    pipe.Flush();
                }
            }
            catch
            {
                // Ignore if existing instance is closing
            }
        }

        private static void StartIpcServer(PetWindow petWindow)
        {
            Task.Run(delegate
            {
                while (true)
                {
                    try
                    {
                        using (NamedPipeServerStream server = new NamedPipeServerStream(PipeName, PipeDirection.In))
                        {
                            server.WaitForConnection();
                            using (StreamReader reader = new StreamReader(server, Encoding.UTF8))
                            {
                                string json = reader.ReadToEnd();
                                if (!string.IsNullOrWhiteSpace(json))
                                {
                                    JavaScriptSerializer ser = new JavaScriptSerializer();
                                    Dictionary<string, string> msg = ser.Deserialize<Dictionary<string, string>>(json);
                                    if (msg != null)
                                    {
                                        string lsAddr = msg.ContainsKey("lsAddress") ? msg["lsAddress"] : "";
                                        string csrf = msg.ContainsKey("csrfToken") ? msg["csrfToken"] : "";
                                        string appData = msg.ContainsKey("appDataDir") ? msg["appDataDir"] : "";
                                        string agentApi = msg.ContainsKey("agentApiExe") ? msg["agentApiExe"] : "";
                                        if (!string.IsNullOrEmpty(lsAddr) && !string.IsNullOrEmpty(csrf))
                                        {
                                            petWindow.OnExternalSessionHandoff(lsAddr, csrf, appData, agentApi);
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch
                    {
                        Thread.Sleep(500);
                    }
                }
            });
        }
    }
}
