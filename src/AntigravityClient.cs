using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace GeminiDesktopPet
{
    public enum AntigravityConnectionState
    {
        OfflineNoSession = 0,
        OfflineUnreachable = 1,
        OnlineIdle = 2,
        OnlineBusy = 3
    }

    public class AntigravityStatus
    {
        public AntigravityConnectionState State { get; set; }
        public bool IsProcessRunning { get; set; }
        public string ActiveSummary { get; set; }
        public string StatusText { get; set; }
        public string DetailText { get; set; }
    }

    public class ChatResult
    {
        public bool Success { get; set; }
        public string Reply { get; set; }
        public string ConversationId { get; set; }
        public string ErrorMessage { get; set; }
        public bool IsOfflineError { get; set; }
    }

    /// <summary>
    /// Connects to the running local Antigravity Language Server via official
    /// ConversationService (Connect HTTP+JSON) and agentapi CLI, and reads replies
    /// from the local conversation transcript.
    /// </summary>
    public class AntigravityClient
    {
        private readonly object _lock = new object();
        private string _lsAddress;
        private string _csrfToken;
        private string _appDataDir;
        private string _agentApiExe;
        private string _currentConversationId;

        public AntigravityClient()
        {
            RefreshFromEnvironment();
        }

        public string CurrentConversationId
        {
            get
            {
                lock (_lock) { return _currentConversationId; }
            }
            set
            {
                lock (_lock) { _currentConversationId = value ?? ""; }
            }
        }

        public bool HasSessionCredentials
        {
            get
            {
                lock (_lock)
                {
                    return !string.IsNullOrEmpty(_lsAddress) && !string.IsNullOrEmpty(_csrfToken);
                }
            }
        }

        public void RefreshFromEnvironment()
        {
            string lsAddr = Environment.GetEnvironmentVariable("ANTIGRAVITY_LS_ADDRESS");
            string csrf = Environment.GetEnvironmentVariable("ANTIGRAVITY_CSRF_TOKEN");
            string appData = Environment.GetEnvironmentVariable("ANTIGRAVITY_APP_DATA_DIR");
            string agentApi = Environment.GetEnvironmentVariable("ANTIGRAVITY_AGENTAPI_EXE");

            if (string.IsNullOrEmpty(appData))
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                appData = Path.Combine(home, ".gemini", "antigravity");
            }

            if (string.IsNullOrEmpty(agentApi))
            {
                string candidate = Path.Combine(appData, "bin", "agentapi.bat");
                if (File.Exists(candidate))
                {
                    agentApi = candidate;
                }
            }

            UpdateConnection(lsAddr, csrf, appData, agentApi);
        }

        public void UpdateConnection(string lsAddress, string csrfToken, string appDataDir, string agentApiExe)
        {
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(lsAddress)) _lsAddress = lsAddress.Trim();
                if (!string.IsNullOrEmpty(csrfToken)) _csrfToken = csrfToken.Trim();
                if (!string.IsNullOrEmpty(appDataDir)) _appDataDir = appDataDir.Trim();
                if (!string.IsNullOrEmpty(agentApiExe)) _agentApiExe = agentApiExe.Trim();
            }
        }

        public void ResetConversation()
        {
            CurrentConversationId = "";
        }

        public bool IsAntigravityProcessRunning()
        {
            try
            {
                Process[] p1 = Process.GetProcessesByName("Antigravity");
                if (p1 != null && p1.Length > 0) return true;
                Process[] p2 = Process.GetProcessesByName("language_server");
                if (p2 != null && p2.Length > 0) return true;
            }
            catch
            {
                // Ignore permission errors
            }
            return false;
        }

        public bool TryLaunchAntigravity()
        {
            try
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string[] candidates = new string[]
                {
                    Path.Combine(localAppData, "Programs", "antigravity", "Antigravity.exe"),
                    Path.Combine(localAppData, "Programs", "Antigravity", "Antigravity.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Antigravity", "Antigravity.exe")
                };

                foreach (string exe in candidates)
                {
                    if (File.Exists(exe))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = exe,
                            UseShellExecute = true
                        });
                        return true;
                    }
                }

                // Fallback: open antigravity:// URI scheme
                Process.Start(new ProcessStartInfo
                {
                    FileName = "antigravity://",
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        public async Task<AntigravityStatus> CheckStatusAsync(bool checkActivity)
        {
            return await Task.Run(delegate
            {
                AntigravityStatus status = new AntigravityStatus();
                status.IsProcessRunning = IsAntigravityProcessRunning();

                string lsAddr;
                string csrf;
                lock (_lock)
                {
                    lsAddr = _lsAddress;
                    csrf = _csrfToken;
                }

                if (string.IsNullOrEmpty(lsAddr) || string.IsNullOrEmpty(csrf))
                {
                    status.State = AntigravityConnectionState.OfflineNoSession;
                    status.StatusText = status.IsProcessRunning
                        ? PetI18n.T("Waiting for Plugin", "等待反重力插件连接")
                        : PetI18n.T("Offline", "反重力未运行");
                    status.DetailText = status.IsProcessRunning
                        ? PetI18n.T(
                            "Antigravity is running. Enable \"Gemini Desktop Pet\" under Antigravity -> Plugins to connect.",
                            "检测到 Antigravity 已运行，请在 Antigravity 的 Plugins 中启用「Gemini Desktop Pet」以建立连接。")
                        : PetI18n.T(
                            "Antigravity is not running. Launch Antigravity and enable this plugin to start chatting.",
                            "反重力 (Antigravity) 当前未运行，请先启动 Antigravity 并启用本插件后即可对话。");
                    return status;
                }

                try
                {
                    string body = checkActivity ? "{\"pageSize\":5,\"includeArchived\":false}" : "{\"pageSize\":1,\"includeArchived\":false}";
                    string json = PostConnectRpc(lsAddr, csrf, "product.v1.ConversationService", "ListConversations", body, 2500);
                    if (json == null)
                    {
                        status.State = AntigravityConnectionState.OfflineUnreachable;
                        status.StatusText = PetI18n.T("Offline", "反重力未运行");
                        status.DetailText = PetI18n.T(
                            "Cannot reach local Antigravity service. Please make sure Antigravity is running.",
                            "无法连接到本地 Antigravity 服务，请确认反重力正在运行。");
                        return status;
                    }

                    status.State = AntigravityConnectionState.OnlineIdle;
                    status.StatusText = PetI18n.T("Online", "反重力在线");
                    status.DetailText = PetI18n.T("Connected to local Antigravity", "已连接到本地 Antigravity");

                    if (checkActivity)
                    {
                        string busySummary = FindRunningConversationSummary(json);
                        if (!string.IsNullOrEmpty(busySummary))
                        {
                            status.State = AntigravityConnectionState.OnlineBusy;
                            status.ActiveSummary = busySummary;
                            status.StatusText = PetI18n.T("Working", "反重力工作中");
                            status.DetailText = busySummary;
                        }
                    }

                    return status;
                }
                catch
                {
                    status.State = AntigravityConnectionState.OfflineUnreachable;
                    status.StatusText = PetI18n.T("Offline", "反重力未运行");
                    status.DetailText = PetI18n.T(
                        "Disconnected from local Antigravity. Please launch Antigravity first.",
                        "与本地 Antigravity 的连接已断开，请先启动 Antigravity。");
                    return status;
                }
            });
        }

        public async Task<ChatResult> SendPromptAsync(string prompt, string modelAlias, Action<string> onProgress)
        {
            return await Task.Run(delegate
            {
                ChatResult result = new ChatResult();
                string lsAddr;
                string csrf;
                string appData;
                string agentApi;
                string convId;

                lock (_lock)
                {
                    lsAddr = _lsAddress;
                    csrf = _csrfToken;
                    appData = _appDataDir;
                    agentApi = _agentApiExe;
                    convId = _currentConversationId;
                }

                if (string.IsNullOrEmpty(lsAddr) || string.IsNullOrEmpty(csrf))
                {
                    result.Success = false;
                    result.IsOfflineError = true;
                    result.ErrorMessage = PetI18n.T(
                        "Antigravity is not running or was not started via the plugin. Please open Antigravity and enable Gemini Desktop Pet.",
                        "反重力 (Antigravity) 未运行或未通过插件启动，请先打开 Antigravity 并启用本插件。");
                    return result;
                }

                // Verify server is alive first
                try
                {
                    string ping = PostConnectRpc(lsAddr, csrf, "product.v1.ConversationService", "ListConversations", "{\"pageSize\":1}", 2500);
                    if (ping == null)
                    {
                        result.Success = false;
                        result.IsOfflineError = true;
                        result.ErrorMessage = PetI18n.T(
                            "Antigravity is currently offline. Please launch Antigravity and try again.",
                            "反重力 (Antigravity) 当前未运行，请先启动 Antigravity 后再试。");
                        return result;
                    }
                }
                catch
                {
                    result.Success = false;
                    result.IsOfflineError = true;
                    result.ErrorMessage = PetI18n.T(
                        "Antigravity is currently offline. Please launch Antigravity and try again.",
                        "反重力 (Antigravity) 当前未运行，请先启动 Antigravity 后再试。");
                    return result;
                }

                string model = string.IsNullOrEmpty(modelAlias) ? "flash" : modelAlias;
                int previousStepIndex = -1;
                bool sentViaExisting = false;

                // Try continuing the current conversation via agentapi send-message --as-user
                if (!string.IsNullOrEmpty(convId) && !string.IsNullOrEmpty(agentApi) && File.Exists(agentApi))
                {
                    previousStepIndex = GetLatestTranscriptStepIndex(appData, convId);
                    if (onProgress != null) onProgress(PetI18n.T("Sending to Antigravity...", "正在发送给反重力..."));
                    if (TrySendViaAgentApi(agentApi, lsAddr, csrf, convId, prompt, model))
                    {
                        sentViaExisting = true;
                    }
                }

                // Otherwise create a fresh conversation via ConversationService/CreateConversation
                if (!sentViaExisting)
                {
                    if (onProgress != null) onProgress(PetI18n.T("Starting Antigravity chat...", "正在唤醒反重力对话..."));
                    previousStepIndex = -1;
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["title"] = MakeShortTitle(prompt);
                    payload["model"] = model;
                    payload["tags"] = new string[] { "gemini-desktop-pet" };
                    List<Dictionary<string, object>> promptList = new List<Dictionary<string, object>>();
                    Dictionary<string, object> textItem = new Dictionary<string, object>();
                    textItem["text"] = prompt;
                    promptList.Add(textItem);
                    payload["prompt"] = promptList;

                    string reqBody = ser.Serialize(payload);
                    string respJson;
                    try
                    {
                        respJson = PostConnectRpc(lsAddr, csrf, "product.v1.ConversationService", "CreateConversation", reqBody, 15000);
                    }
                    catch (Exception ex)
                    {
                        result.Success = false;
                        result.IsOfflineError = true;
                        result.ErrorMessage = PetI18n.T("Failed to connect to Antigravity: ", "连接反重力失败：") + ex.Message;
                        return result;
                    }

                    convId = ExtractConversationId(respJson);
                    if (string.IsNullOrEmpty(convId))
                    {
                        result.Success = false;
                        result.ErrorMessage = PetI18n.T(
                            "Failed to create an Antigravity conversation. Please check your Antigravity sign-in status.",
                            "创建反重力对话失败，请检查 Antigravity 登录状态。");
                        return result;
                    }
                    CurrentConversationId = convId;
                }

                // Poll GetConversation + transcript until the agent finishes this turn
                if (onProgress != null) onProgress(PetI18n.T("Gemini-chan is thinking...", "Gemini 娘正在思考中..."));
                DateTime deadline = DateTime.UtcNow.AddSeconds(120);
                bool sawRunning = false;
                string latestReply = "";
                int idleAfterStartTicks = 0;

                while (DateTime.UtcNow < deadline)
                {
                    Thread.Sleep(650);

                    string runState = GetConversationRunState(lsAddr, csrf, convId);
                    if (runState == "RUN_STATE_RUNNING")
                    {
                        sawRunning = true;
                        idleAfterStartTicks = 0;
                    }

                    string reply = ReadLatestAssistantReply(appData, convId, previousStepIndex);
                    if (!string.IsNullOrEmpty(reply))
                    {
                        latestReply = reply;
                    }

                    if (runState == "RUN_STATE_IDLE")
                    {
                        if (!string.IsNullOrEmpty(latestReply))
                        {
                            break;
                        }
                        if (sawRunning)
                        {
                            idleAfterStartTicks++;
                            if (idleAfterStartTicks >= 3) break;
                        }
                        else
                        {
                            idleAfterStartTicks++;
                            if (idleAfterStartTicks >= 12) break;
                        }
                    }
                    else if (runState == "OFFLINE")
                    {
                        result.Success = false;
                        result.IsOfflineError = true;
                        result.ErrorMessage = PetI18n.T(
                            "Antigravity disconnected while generating a reply.",
                            "反重力在回答过程中已断开连接。");
                        return result;
                    }
                }

                if (string.IsNullOrEmpty(latestReply))
                {
                    latestReply = ReadLatestAssistantReply(appData, convId, previousStepIndex);
                }

                result.ConversationId = convId;
                if (!string.IsNullOrEmpty(latestReply))
                {
                    result.Success = true;
                    result.Reply = latestReply.Trim();
                }
                else
                {
                    result.Success = true;
                    result.Reply = PetI18n.T(
                        "Sent to Antigravity (the task is still running or completed — check the main Antigravity window for full details ✨).",
                        "已发送至反重力对话（任务仍在后台运行或已完成，可在 Antigravity 主窗口查看完整详情 ✨）。");
                }
                return result;
            });
        }

        private string PostConnectRpc(string lsAddr, string csrf, string service, string method, string jsonBody, int timeoutMs)
        {
            string url = string.Format("http://{0}/{1}/{2}", lsAddr, service, method);
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.Headers["Connect-Protocol-Version"] = "1";
            req.Headers["x-antigravity-csrf-token"] = csrf;
            req.Headers["x-codeium-csrf-token"] = csrf;

            byte[] bytes = Encoding.UTF8.GetBytes(jsonBody ?? "{}");
            req.ContentLength = bytes.Length;
            using (Stream reqStream = req.GetRequestStream())
            {
                reqStream.Write(bytes, 0, bytes.Length);
            }

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream respStream = resp.GetResponseStream())
            using (StreamReader reader = new StreamReader(respStream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private bool TrySendViaAgentApi(string agentApiExe, string lsAddr, string csrf, string convId, string prompt, string model)
        {
            try
            {
                bool isBat = agentApiExe.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) ||
                             agentApiExe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.EnvironmentVariables["ANTIGRAVITY_LS_ADDRESS"] = lsAddr;
                psi.EnvironmentVariables["ANTIGRAVITY_CSRF_TOKEN"] = csrf;

                string escapedPrompt = EscapeArg(prompt);
                string args = string.Format("send-message --as-user --model={0} {1} {2}", model, convId, escapedPrompt);

                if (isBat)
                {
                    psi.FileName = "cmd.exe";
                    psi.Arguments = string.Format("/c \"\"{0}\" {1}\"", agentApiExe, args);
                }
                else
                {
                    psi.FileName = agentApiExe;
                    psi.Arguments = args;
                }

                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    if (!p.WaitForExit(15000))
                    {
                        try { p.Kill(); } catch { }
                        return false;
                    }
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string EscapeArg(string value)
        {
            if (string.IsNullOrEmpty(value)) return "\"\"";
            string clean = value.Replace("\r\n", " ").Replace("\n", " ").Replace("\"", "\\\"");
            return "\"" + clean + "\"";
        }

        private string GetConversationRunState(string lsAddr, string csrf, string convId)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> req = new Dictionary<string, object>();
                req["conversationId"] = convId;
                string json = PostConnectRpc(lsAddr, csrf, "product.v1.ConversationService", "GetConversation", ser.Serialize(req), 4000);
                if (string.IsNullOrEmpty(json)) return "OFFLINE";

                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root == null) return "UNKNOWN";

                Dictionary<string, object> conv = root.ContainsKey("conversation")
                    ? root["conversation"] as Dictionary<string, object>
                    : root;

                if (conv != null && conv.ContainsKey("state"))
                {
                    Dictionary<string, object> state = conv["state"] as Dictionary<string, object>;
                    if (state != null && state.ContainsKey("runState") && state["runState"] != null)
                    {
                        return state["runState"].ToString();
                    }
                }
                return "UNKNOWN";
            }
            catch
            {
                return "OFFLINE";
            }
        }

        private static string FindRunningConversationSummary(string listJson)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(listJson);
                if (root == null || !root.ContainsKey("conversations")) return "";
                object[] convs = root["conversations"] as object[];
                if (convs == null) return "";

                foreach (object item in convs)
                {
                    Dictionary<string, object> conv = item as Dictionary<string, object>;
                    if (conv == null || !conv.ContainsKey("state")) continue;
                    Dictionary<string, object> state = conv["state"] as Dictionary<string, object>;
                    if (state == null || !state.ContainsKey("runState")) continue;
                    string runState = state["runState"] != null ? state["runState"].ToString() : "";
                    if (runState == "RUN_STATE_RUNNING")
                    {
                        string title = "";
                        if (conv.ContainsKey("annotations"))
                        {
                            Dictionary<string, object> ann = conv["annotations"] as Dictionary<string, object>;
                            if (ann != null && ann.ContainsKey("title") && ann["title"] != null)
                            {
                                title = ann["title"].ToString();
                            }
                        }
                        if (string.IsNullOrEmpty(title) && state.ContainsKey("summary") && state["summary"] != null)
                        {
                            title = state["summary"].ToString();
                        }
                        if (string.IsNullOrEmpty(title)) title = PetI18n.T("Working on task...", "正在处理任务...");
                        if (title.Length > 26) title = title.Substring(0, 26) + "...";
                        return title;
                    }
                }
            }
            catch
            {
            }
            return "";
        }

        private static string ExtractConversationId(string respJson)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(respJson);
                if (root == null) return "";
                if (root.ContainsKey("conversation"))
                {
                    Dictionary<string, object> conv = root["conversation"] as Dictionary<string, object>;
                    if (conv != null && conv.ContainsKey("id") && conv["id"] != null)
                    {
                        return conv["id"].ToString();
                    }
                }
                if (root.ContainsKey("id") && root["id"] != null)
                {
                    return root["id"].ToString();
                }
            }
            catch
            {
            }
            return "";
        }

        private static string GetTranscriptPath(string appDataDir, string convId, bool full)
        {
            string fileName = full ? "transcript_full.jsonl" : "transcript.jsonl";
            return Path.Combine(appDataDir, "brain", convId, ".system_generated", "logs", fileName);
        }

        private static int GetLatestTranscriptStepIndex(string appDataDir, string convId)
        {
            try
            {
                string path = GetTranscriptPath(appDataDir, convId, false);
                if (!File.Exists(path)) return -1;
                string[] lines = ReadAllLinesShared(path);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;
                int maxStep = -1;
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    if (string.IsNullOrWhiteSpace(lines[i])) continue;
                    try
                    {
                        Dictionary<string, object> obj = ser.Deserialize<Dictionary<string, object>>(lines[i]);
                        if (obj != null && obj.ContainsKey("step_index"))
                        {
                            maxStep = Convert.ToInt32(obj["step_index"]);
                            break;
                        }
                    }
                    catch { }
                }
                return maxStep;
            }
            catch
            {
                return -1;
            }
        }

        private static string ReadLatestAssistantReply(string appDataDir, string convId, int afterStepIndex)
        {
            try
            {
                string compactPath = GetTranscriptPath(appDataDir, convId, false);
                if (!File.Exists(compactPath)) return "";

                string[] lines = ReadAllLinesShared(compactPath);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;

                int matchedStep = -1;
                string matchedContent = "";
                bool isTruncated = false;

                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    string line = lines[i];
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    if (line.IndexOf("\"PLANNER_RESPONSE\"", StringComparison.Ordinal) < 0) continue;

                    try
                    {
                        Dictionary<string, object> obj = ser.Deserialize<Dictionary<string, object>>(line);
                        if (obj == null) continue;

                        int stepIndex = obj.ContainsKey("step_index") ? Convert.ToInt32(obj["step_index"]) : 0;
                        if (stepIndex <= afterStepIndex) break;

                        string type = obj.ContainsKey("type") && obj["type"] != null ? obj["type"].ToString() : "";
                        if (type != "PLANNER_RESPONSE") continue;

                        if (obj.ContainsKey("content") && obj["content"] != null)
                        {
                            string content = obj["content"].ToString().Trim();
                            if (!string.IsNullOrEmpty(content))
                            {
                                matchedStep = stepIndex;
                                matchedContent = content;
                                if (obj.ContainsKey("truncated_fields"))
                                {
                                    isTruncated = true;
                                }
                                break;
                            }
                        }
                    }
                    catch
                    {
                    }
                }

                if (isTruncated && matchedStep >= 0)
                {
                    string fullPath = GetTranscriptPath(appDataDir, convId, true);
                    if (File.Exists(fullPath))
                    {
                        string[] fullLines = ReadAllLinesShared(fullPath);
                        for (int i = fullLines.Length - 1; i >= 0; i--)
                        {
                            if (string.IsNullOrWhiteSpace(fullLines[i])) continue;
                            try
                            {
                                Dictionary<string, object> obj = ser.Deserialize<Dictionary<string, object>>(fullLines[i]);
                                if (obj != null && obj.ContainsKey("step_index") && Convert.ToInt32(obj["step_index"]) == matchedStep)
                                {
                                    if (obj.ContainsKey("content") && obj["content"] != null)
                                    {
                                        return obj["content"].ToString().Trim();
                                    }
                                    break;
                                }
                            }
                            catch { }
                        }
                    }
                }

                return matchedContent;
            }
            catch
            {
                return "";
            }
        }

        private static string[] ReadAllLinesShared(string path)
        {
            List<string> lines = new List<string>();
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    lines.Add(line);
                }
            }
            return lines.ToArray();
        }

        private static string MakeShortTitle(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt)) return "Gemini Pet Chat";
            string single = prompt.Replace("\r", " ").Replace("\n", " ").Trim();
            if (single.Length > 32) single = single.Substring(0, 32) + "...";
            return "Gemini Pet: " + single;
        }
    }
}
