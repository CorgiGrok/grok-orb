using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;


[assembly: AssemblyTitle("Grok Orb")]
[assembly: AssemblyProduct("Grok Orb")]
[assembly: AssemblyDescription("Desktop orb that shows which Grok Bot just sent a message, with a colored speech bubble. Click the bubble or orb to open that bot's chat.")]
[assembly: AssemblyCompany("Corgi Grok")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace GrokOrb
{
    // ---- Win32 per-pixel alpha layered window (zero color-key fringe) ----

    internal static class Native
    {
        public const int ULW_ALPHA = 2;
        public const byte AC_SRC_OVER = 0;
        public const byte AC_SRC_ALPHA = 1;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE { public int CX, CY; public SIZE(int cx, int cy) { CX = cx; CY = cy; } }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObject);
    }

    // ---- Windows Core Audio COM interop (GUIDs and vtable order from the Windows SDK headers) ----

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorCoClass { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, int streamFlags, out IAudioSessionControl control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, int streamFlags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
        [PreserveSig] int RegisterSessionNotification(IntPtr notification);
        [PreserveSig] int UnregisterSessionNotification(IntPtr notification);
        [PreserveSig] int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionId, IntPtr notification);
        [PreserveSig] int UnregisterDuckNotification(IntPtr notification);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionControl
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr eventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr eventContext);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(ref Guid grouping, IntPtr eventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr notifications);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr notifications);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr eventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr eventContext);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(ref Guid grouping, IntPtr eventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr notifications);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr notifications);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference(bool optOut);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
        [PreserveSig] int GetMeteringChannelCount(out int count);
        [PreserveSig] int GetChannelsPeakValues(int count, [Out, MarshalAs(UnmanagedType.LPArray)] float[] peaks);
        [PreserveSig] int QueryHardwareSupport(out int mask);
    }

    // Reads peak levels across all active playback devices so speakers, headsets, and communications endpoints all work.
    internal class AudioWatcher
    {
        private const int CLSCTX_ALL = 23;
        private List<IAudioMeterInformation> masterMeters = new List<IAudioMeterInformation>();
        private List<IAudioMeterInformation> grokMeters = new List<IAudioMeterInformation>();
        private DateTime nextRefresh = DateTime.MinValue;
        public bool AllSystemAudio = false;

        private static void Release(object o)
        {
            try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch { }
        }

        private void ClearMeters()
        {
            foreach (IAudioMeterInformation m in masterMeters) Release(m);
            foreach (IAudioMeterInformation m in grokMeters) Release(m);
            masterMeters.Clear();
            grokMeters.Clear();
        }

        private static bool NameMatches(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            s = s.ToLowerInvariant();
            return s.Contains("grok") || s.Contains("cursor");
        }

        private static bool IsGrokSession(uint pid, string sessionId)
        {
            if (NameMatches(sessionId)) return true;
            if (pid == 0) return false;
            try { using (Process p = Process.GetProcessById((int)pid)) { return NameMatches(p.ProcessName); } }
            catch { return false; }
        }

        private void RefreshAll()
        {
            ClearMeters();
            IMMDeviceEnumerator en = null;
            IMMDeviceCollection col = null;
            try
            {
                en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCoClass());
                if (en.EnumAudioEndpoints(0 /*eRender*/, 1 /*DEVICE_STATE_ACTIVE*/, out col) != 0 || col == null) return;
                uint dcount = 0;
                if (col.GetCount(out dcount) != 0) return;

                Guid iidMeter = typeof(IAudioMeterInformation).GUID;
                Guid iidMgr = typeof(IAudioSessionManager2).GUID;

                for (uint d = 0; d < dcount; d++)
                {
                    IMMDevice dev = null;
                    IAudioSessionManager2 mgr = null;
                    IAudioSessionEnumerator list = null;
                    try
                    {
                        if (col.Item(d, out dev) != 0 || dev == null) continue;

                        object o;
                        if (dev.Activate(ref iidMeter, CLSCTX_ALL, IntPtr.Zero, out o) == 0 && o is IAudioMeterInformation)
                            masterMeters.Add((IAudioMeterInformation)o);

                        if (dev.Activate(ref iidMgr, CLSCTX_ALL, IntPtr.Zero, out o) != 0 || !(o is IAudioSessionManager2)) continue;
                        mgr = (IAudioSessionManager2)o;
                        if (mgr.GetSessionEnumerator(out list) != 0 || list == null) continue;

                        int scount = 0;
                        if (list.GetCount(out scount) != 0) continue;
                        for (int i = 0; i < scount; i++)
                        {
                            IAudioSessionControl ctl = null;
                            try
                            {
                                if (list.GetSession(i, out ctl) != 0 || ctl == null) continue;
                                int state;
                                if (ctl.GetState(out state) == 0 && state == 2) { Release(ctl); continue; } // expired
                                uint pid = 0;
                                string sid = null;
                                IAudioSessionControl2 ctl2 = ctl as IAudioSessionControl2;
                                if (ctl2 != null)
                                {
                                    ctl2.GetProcessId(out pid);
                                    ctl2.GetSessionIdentifier(out sid);
                                }
                                IAudioMeterInformation sm = ctl as IAudioMeterInformation;
                                if (sm != null && IsGrokSession(pid, sid))
                                    grokMeters.Add(sm);
                                else
                                    Release(ctl);
                            }
                            catch { Release(ctl); }
                        }
                    }
                    catch { }
                    finally { Release(list); Release(mgr); Release(dev); }
                }
            }
            catch { }
            finally { Release(col); Release(en); }
        }

        public float GetPeak()
        {
            try
            {
                if (DateTime.UtcNow >= nextRefresh)
                {
                    RefreshAll();
                    nextRefresh = DateTime.UtcNow.AddSeconds(2);
                }
                float peak = 0f, p;
                List<IAudioMeterInformation> list = AllSystemAudio ? masterMeters : grokMeters;
                foreach (IAudioMeterInformation m in list)
                {
                    if (m != null && m.GetPeakValue(out p) == 0 && p > peak) peak = p;
                }
                return peak;
            }
            catch { ClearMeters(); nextRefresh = DateTime.MinValue; return 0f; }
        }
    }

    // ---- Newest bot message from the Grok Bot xAI hub (desktop orb speech bubbles) ----

    internal class LatestMsg
    {
        public string Id, BotId, Name, ColorHex, Text;
        public long Ts;
    }


    // Loaded from the user's own config. Names and colors never come from the network.
    internal static class KnownBots
    {
        private static readonly Dictionary<string, string[]> Map = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        public static void Clear() { Map.Clear(); }

        public static void Add(string id, string name, string color)
        {
            if (Map.ContainsKey(id)) throw new FormatException("Duplicate bot id: " + id);
            Map.Add(id, new string[] { name, color, id });
        }

        public static bool IsKnown(string id) { return id != null && Map.ContainsKey(id); }
        public static string Name(string id) { return Map[id][0]; }
        public static string Color(string id) { return Map[id][1]; }
        public static string Id(string id) { return Map[id][2]; }
    }

    internal class BotInfo
    {
        public string Id, Name, Color;
    }

    internal static class HubClient
    {
        public const int MaxResponseBytes = 64 * 1024;

        public static string Get(string url)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            Uri target = new Uri(url);
            if (target.Scheme != Uri.UriSchemeHttps && !(target.Scheme == Uri.UriSchemeHttp && OrbConfig.IsLoopback(target)))
                throw new InvalidOperationException("Insecure hub URL.");
            if (target.Scheme == Uri.UriSchemeHttp) req.Proxy = null;
            req.AllowAutoRedirect = false;
            req.Timeout = 6000;
            req.ReadWriteTimeout = 6000;
            req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using (WebResponse resp = req.GetResponse())
                return ReadCapped(resp.GetResponseStream(), MaxResponseBytes);
        }

        public static string ReadCapped(Stream stream, int max)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[8192];
                int n;
                while ((n = stream.Read(buf, 0, buf.Length)) > 0)
                {
                    if (ms.Length + n > max) return null;
                    ms.Write(buf, 0, n);
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }
    }

    internal static class OrbConfig
    {
        public static string LatestUrl;
        public static string HubUrl;
        private const int MaxConfigBytes = 64 * 1024;

        public static string UserConfigPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(appData)) return "";
            return Path.Combine(Path.Combine(appData, "GrokOrb"), "config.json");
        }

        public static string FindConfigPath()
        {
            string userPath = UserConfigPath();
            if (!string.IsNullOrEmpty(userPath) && File.Exists(userPath)) return userPath;
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string path = Path.Combine(dir ?? "", "config.json");
            if (File.Exists(path)) return path;
            return null;
        }

        public static bool TryLoad(out string error)
        {
            error = null;
            string path = FindConfigPath();
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                LoadFrom(path);
                return true;
            }
            catch (Exception ex)
            {
                error = "Could not load " + path + ":\n\n" + ex.Message;
                return false;
            }
        }

        public static void Load()
        {
            string path = FindConfigPath();
            if (string.IsNullOrEmpty(path))
                throw new FileNotFoundException("No config.json found.");
            try { LoadFrom(path); }
            catch (Exception ex)
            {
                throw new FormatException("Could not load " + path + ":\n\n" + ex.Message, ex);
            }
        }

        private static void LoadFrom(string path)
        {
            KnownBots.Clear();
            string json;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (fs.Length > MaxConfigBytes) throw new FormatException("The file is larger than 64 KB.");
                using (StreamReader reader = new StreamReader(fs, Encoding.UTF8, true))
                    json = reader.ReadToEnd();
            }
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = MaxConfigBytes;
            Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(json);
            if (root == null) throw new FormatException("Expected a JSON object.");
            string hub = Required(root, "hubUrl");
            string url = BuildUrl(hub);

            object raw;
            if (!root.TryGetValue("bots", out raw) || raw == null || !(raw is System.Collections.IEnumerable) || raw is string || raw is System.Collections.IDictionary)
                throw new FormatException("\"bots\" must be a list.");
            int count = 0;
            foreach (object item in (System.Collections.IEnumerable)raw)
            {
                Dictionary<string, object> b = item as Dictionary<string, object>;
                if (b == null) throw new FormatException("Each bot must be a JSON object.");
                string id = Required(b, "id");
                string name = Required(b, "name");
                string color = Required(b, "color");
                ValidateBot(id, name, color);
                KnownBots.Add(id, name, color);
                count++;
            }
            if (count == 0) throw new FormatException("\"bots\" must contain at least one bot.");
            HubUrl = hub.Trim().TrimEnd('/');
            LatestUrl = url;
        }

        public static List<BotInfo> FetchBots(string hubUrl)
        {
            hubUrl = (hubUrl ?? "").Trim();
            string latest = BuildUrl(hubUrl);
            string botsUrl = latest;
            if (botsUrl.EndsWith("/api/latest", StringComparison.OrdinalIgnoreCase))
                botsUrl = botsUrl.Substring(0, botsUrl.Length - "/api/latest".Length) + "/api/bots";
            string json;
            try { json = HubClient.Get(botsUrl); }
            catch (Exception ex)
            {
                throw new FormatException("Could not reach the hub.\n\n" + ex.Message, ex);
            }
            if (json == null) throw new FormatException("The hub response was larger than 64 KB.");
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = HubClient.MaxResponseBytes;
            object raw;
            try { raw = js.DeserializeObject(json); }
            catch (Exception ex) { throw new FormatException("The hub did not return a bot list.\n\n" + ex.Message, ex); }
            System.Collections.IEnumerable list = raw as System.Collections.IEnumerable;
            if (list == null || raw is string || raw is System.Collections.IDictionary)
                throw new FormatException("The hub did not return a bot list.");
            List<BotInfo> bots = new List<BotInfo>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (object item in list)
            {
                Dictionary<string, object> b = item as Dictionary<string, object>;
                if (b == null) throw new FormatException("Each bot from the hub must be a JSON object.");
                string id = Required(b, "id");
                string name = Required(b, "name");
                string color = Required(b, "color");
                ValidateBot(id, name, color);
                if (seen.ContainsKey(id)) throw new FormatException("Duplicate bot id: " + id);
                seen[id] = true;
                BotInfo info = new BotInfo();
                info.Id = id;
                info.Name = name;
                info.Color = color;
                bots.Add(info);
            }
            if (bots.Count == 0) throw new FormatException("The hub has no bots configured yet.");
            return bots;
        }

        public static void Save(string hubUrl, List<BotInfo> bots)
        {
            if (bots == null || bots.Count == 0) throw new FormatException("\"bots\" must contain at least one bot.");
            hubUrl = (hubUrl ?? "").Trim();
            string url = BuildUrl(hubUrl);
            string path = UserConfigPath();
            if (string.IsNullOrEmpty(path)) throw new FormatException("Could not find the AppData folder.");
            string dir = Path.GetDirectoryName(path);
            Directory.CreateDirectory(dir);

            StringBuilder sb = new StringBuilder();
            sb.Append("{\r\n  \"hubUrl\": ");
            sb.Append(Quote(hubUrl.Trim().TrimEnd('/')));
            sb.Append(",\r\n  \"bots\": [\r\n");
            for (int i = 0; i < bots.Count; i++)
            {
                BotInfo b = bots[i];
                ValidateBot(b.Id, b.Name, b.Color);
                sb.Append("    { \"id\": ");
                sb.Append(Quote(b.Id));
                sb.Append(", \"name\": ");
                sb.Append(Quote(b.Name));
                sb.Append(", \"color\": ");
                sb.Append(Quote(b.Color));
                sb.Append(" }");
                if (i < bots.Count - 1) sb.Append(",");
                sb.Append("\r\n");
            }
            sb.Append("  ]\r\n}\r\n");
            string json = sb.ToString();
            if (Encoding.UTF8.GetByteCount(json) > MaxConfigBytes)
                throw new FormatException("The configuration is larger than 64 KB.");

            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);

            KnownBots.Clear();
            foreach (BotInfo b in bots) KnownBots.Add(b.Id, b.Name, b.Color);
            HubUrl = hubUrl.Trim().TrimEnd('/');
            LatestUrl = url;
        }

        private static string Quote(string value)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            foreach (char c in value ?? "")
            {
                if (c == '"' || c == '\\') { sb.Append('\\'); sb.Append(c); }
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u" + ((int)c).ToString("x4"));
                else sb.Append(c);
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static void ValidateBot(string id, string name, string color)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,127}\z"))
                throw new FormatException("Each bot id must be 1-128 letters, digits, '-' or '_'.");
            if (name.Trim().Length == 0 || name.Length > 100)
                throw new FormatException("Each bot name must be 1-100 characters.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(color, @"\A#[0-9A-Fa-f]{6}\z"))
                throw new FormatException("Each bot color must look like #1084FE.");
        }

        private static string Required(Dictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || !(v is string) || ((string)v).Length == 0)
                throw new FormatException("\"" + key + "\" must be a non-empty string.");
            return (string)v;
        }

        public static bool IsLoopback(Uri uri)
        {
            string h = uri.Host;
            return h.Equals("localhost", StringComparison.OrdinalIgnoreCase) || h == "127.0.0.1" || h == "[::1]" || h == "::1";
        }

        private static string BuildUrl(string value)
        {
            const string error = "\"hubUrl\" must be an HTTPS address, such as https://your-hub.your-tailnet.ts.net. HTTP is allowed only for localhost, 127.0.0.1 or [::1].";
            foreach (char c in value)
                if (char.IsWhiteSpace(c) || char.IsControl(c) || c == '\\') throw new FormatException(error);

            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
                value,
                @"\A(?<scheme>https?)://(?<host>\[[0-9A-Fa-f:.]+\]|[A-Za-z0-9](?:[A-Za-z0-9.-]*[A-Za-z0-9])?)(?::(?<port>[0-9]{1,5}))?(?<path>/[^?#\\]*)?\z",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (!m.Success) throw new FormatException(error);

            string baseUrl = value.TrimEnd('/');
            if (!m.Groups["path"].Value.TrimEnd('/').EndsWith("/api/latest", StringComparison.Ordinal))
                baseUrl += "/api/latest";
            Uri uri;
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out uri) || string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new FormatException(error);
            if (uri.Scheme == Uri.UriSchemeHttps) return uri.AbsoluteUri;
            string literalHost = m.Groups["host"].Value;
            bool literalLocal = literalHost.Equals("localhost", StringComparison.OrdinalIgnoreCase) || literalHost == "127.0.0.1" || literalHost == "[::1]";
            if (uri.Scheme == Uri.UriSchemeHttp && literalLocal && IsLoopback(uri)) return uri.AbsoluteUri;
            throw new FormatException(error);
        }
    }

    internal class LatestPoller
    {
        public readonly string Url;
        private readonly Control owner;
        private readonly Action<LatestMsg> onMessage;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private int busy = 0;
        private bool primed = false;
        private string lastId = null;
        public Action<LatestMsg> Seen;

        public LatestPoller(Control owner, Action<LatestMsg> onMessage)
        {
            this.owner = owner;
            this.onMessage = onMessage;
            Url = OrbConfig.LatestUrl;
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            timer.Interval = 4000;
            timer.Tick += delegate { Poll(); };
        }

        public void Start() { Poll(); timer.Start(); }
        public void Stop() { timer.Stop(); }

        private void Poll()
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string json = null;
                try { json = HubClient.Get(Url); }
                catch { json = null; }
                try
                {
                    if (owner.IsHandleCreated && !owner.IsDisposed)
                        owner.BeginInvoke(new Action<string>(Deliver), json);
                    else
                        Interlocked.Exchange(ref busy, 0);
                }
                catch { Interlocked.Exchange(ref busy, 0); }
            });
        }

        private void Deliver(string json)
        {
            try
            {
                if (json == null) return;
                LatestMsg m = Parse(json);
                if (m == null) return;
                if (!primed)
                {
                    primed = true; lastId = m.Id;
                    if (Seen != null && m.Ts > 0) Seen(m); // voice color only, according to its timestamp
                    return; // startup: remember, don't pop old messages
                }
                if (m.Id == lastId) return;
                lastId = m.Id;
                if (Seen != null) Seen(m);
                onMessage(m);
            }
            catch { }
            finally { Interlocked.Exchange(ref busy, 0); }
        }

        private static LatestMsg Parse(string json)
        {
            if (json.Length > HubClient.MaxResponseBytes) return null;
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = HubClient.MaxResponseBytes;
            Dictionary<string, object> d;
            try { d = js.Deserialize<Dictionary<string, object>>(json); }
            catch { return null; }
            if (d == null) return null;
            LatestMsg m = new LatestMsg();
            m.Id = Str(d, "id");
            m.BotId = Str(d, "bot_id");
            m.Name = Str(d, "name");
            m.ColorHex = Str(d, "color_hex");
            m.Text = Str(d, "text");
            object ts;
            if (d.TryGetValue("ts", out ts) && (ts is int || ts is long))
                m.Ts = Convert.ToInt64(ts, CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(m.Id) || string.IsNullOrEmpty(m.Text)) return null;
            if (m.Id.Length > 200) return null;
            if (!KnownBots.IsKnown(m.BotId)) return null;   // unknown bot: ignore
            m.BotId = KnownBots.Id(m.BotId);
            m.Name = KnownBots.Name(m.BotId);               // name and color from the user's config
            m.ColorHex = KnownBots.Color(m.BotId);
            if (m.Text.Length > 4000) m.Text = m.Text.Substring(0, 4000);
            return m;
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
        }
    }

    // ---- Speech bubble window: dark glass, bot-colored border, glow and text ----

    internal class SpeechBubbleForm : Form
    {
        private const int MaxBubbleW = 340;
        private const int Pad = 16;       // room for the outer glow
        private const int InnerX = 14, InnerY = 10;
        private const int TailH = 9;
        private const double ExpandSec = 0.28, FadeSec = 0.7;

        private string botName = "", body = "";
        private Color botColor = Color.White;
        private DateTime shownAt = DateTime.MinValue;
        private double holdSec = 8;
        private bool hiding = false;
        private DateTime hideAt;
        private float hideFrom = 1f;
        private bool tailOnRight = true;
        private int anchorX, anchorY;
        private Font nameFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        private Font bodyFont = new Font("Segoe UI", 10.5f, FontStyle.Regular);
        private bool hover = false;
        private string botId = "";
        public Action<string> Clicked;

        public SpeechBubbleForm()
        {
            Cursor = Cursors.Hand;
            MouseEnter += delegate { hover = true; };
            MouseLeave += delegate { hover = false; };
            MouseUp += OnBubbleClick;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ShowIcon = false;
            Text = "Grok Orb Message";
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW (clickable, never takes focus)
                cp.ExStyle |= 0x00080000 | 0x08000000 | 0x00000080;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public bool Active { get { return shownAt != DateTime.MinValue; } }

        public static Color ParseHex(string hex)
        {
            try
            {
                if (hex != null && hex.StartsWith("#")) hex = hex.Substring(1);
                if (hex == null || hex.Length != 6) return Color.White;
                return Color.FromArgb(255,
                    Convert.ToInt32(hex.Substring(0, 2), 16),
                    Convert.ToInt32(hex.Substring(2, 2), 16),
                    Convert.ToInt32(hex.Substring(4, 2), 16));
            }
            catch { return Color.White; }
        }

        // Readable on dark glass: lift dark colors toward white until bright enough.
        public static Color Readable(Color c)
        {
            for (int i = 0; i < 12; i++)
            {
                double lum = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
                if (lum >= 0.55) break;
                c = Mix(c, Color.White, 0.18f);
            }
            return c;
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(255,
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        private void OnBubbleClick(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !Active) return;
            string id = botId;
            hover = false;
            HideNow();
            if (Clicked != null) Clicked(id);
        }

        public void ShowMessage(string bot, string name, string colorHex, string text, Rectangle orb)
        {
            botId = bot ?? "";
            botName = name ?? "";
            body = (text ?? "").Trim();
            if (body.Length > 300)
            {
                int cut = 299;
                if (char.IsHighSurrogate(body[cut - 1])) cut--;
                body = body.Substring(0, cut).TrimEnd() + "\u2026";
            }
            botColor = ParseHex(colorHex);
            holdSec = 8.0 + 4.0 * Math.Min(1.0, body.Length / 300.0);
            shownAt = DateTime.UtcNow;
            hiding = false;
            Size sz = Measure();
            ClientSize = sz;
            Place(orb);
            if (!Visible) Show();
            Render(orb);
        }

        public void HideNow()
        {
            if (!Active || hiding) return;
            hiding = true;
            hideAt = DateTime.UtcNow;
            hideFrom = AlphaNow(hideAt);
        }

        public void Follow(Rectangle orb)
        {
            if (!Active) return;
            Render(orb);
        }

        private Size Measure()
        {
            int maxText = MaxBubbleW - InnerX * 2;
            Size ns = TextRenderer.MeasureText(botName, nameFont, new Size(maxText, 200), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            Size bs = TextRenderer.MeasureText(body, bodyFont, new Size(maxText, 2000), TextFormatFlags.NoPadding | TextFormatFlags.WordBreak);
            int w = Math.Max(ns.Width, bs.Width) + InnerX * 2;
            if (w < 120) w = 120;
            if (w > MaxBubbleW) w = MaxBubbleW;
            int h = InnerY + ns.Height + 4 + bs.Height + InnerY;
            nameH = ns.Height;
            return new Size(w + Pad * 2, h + Pad * 2 + TailH);
        }

        private int nameH = 16;

        private void Place(Rectangle orb)
        {
            Rectangle wa = Screen.FromRectangle(orb).WorkingArea;
            int w = ClientSize.Width, h = ClientSize.Height;
            int left = orb.Left + 10 - w;          // bubble sits left of the orb, tail on its right edge
            tailOnRight = true;
            if (left < wa.Left)
            {
                left = orb.Right - 10;
                tailOnRight = false;
            }
            int top = orb.Top + orb.Height / 2 - (h - TailH) / 2 - Pad / 2;
            if (top < wa.Top) top = wa.Top;
            if (top + h > wa.Bottom) top = wa.Bottom - h;
            anchorX = left; anchorY = top;
            Location = new Point(left, top);
        }

        private float AlphaNow(DateTime now)
        {
            if (!Active) return 0f;
            double age = (now - shownAt).TotalSeconds;
            float a;
            if (age < ExpandSec) a = (float)(age / ExpandSec);
            else if (age < ExpandSec + holdSec) a = 1f;
            else a = 1f - (float)((age - ExpandSec - holdSec) / FadeSec);
            if (hiding)
            {
                float h = 1f - (float)((now - hideAt).TotalSeconds / 0.35);
                a = Math.Min(a, hideFrom * h);
            }
            return Math.Max(0f, Math.Min(1f, a));
        }

        // 0..1 expansion progress, eased out
        private float ExpandNow(DateTime now)
        {
            double age = (now - shownAt).TotalSeconds;
            float t = (float)Math.Max(0.0, Math.Min(1.0, age / ExpandSec));
            return 1f - (1f - t) * (1f - t) * (1f - t);
        }

        private void Render(Rectangle orb)
        {
            if (!IsHandleCreated) return;
            DateTime now = DateTime.UtcNow;
            Place(orb);
            float alpha = AlphaNow(now);
            if (alpha <= 0f && (hiding || (now - shownAt).TotalSeconds > ExpandSec + holdSec))
            {
                shownAt = DateTime.MinValue;
                hiding = false;
                Hide();
                return;
            }
            float grow = 0.86f + 0.14f * ExpandNow(now);
            int W = ClientSize.Width, H = ClientSize.Height;

            using (Bitmap bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                    // Expand from the tail corner nearest the orb
                    float px = tailOnRight ? W - Pad : Pad;
                    float py = H - Pad;
                    g.TranslateTransform(px, py);
                    g.ScaleTransform(grow, grow);
                    g.TranslateTransform(-px, -py);

                    RectangleF box = new RectangleF(Pad, Pad, W - Pad * 2, H - Pad * 2 - TailH);
                    using (GraphicsPath path = RoundedRect(box, 14f))
                    {
                        // tail
                        float tx = tailOnRight ? box.Right - 34f : box.Left + 34f;
                        path.AddPolygon(new PointF[] {
                            new PointF(tx - 9f, box.Bottom - 1f),
                            new PointF(tx + 9f, box.Bottom - 1f),
                            new PointF(tailOnRight ? tx + 16f : tx - 16f, box.Bottom + TailH) });

                        for (int i = 5; i >= 1; i--)
                        {
                            using (Pen glow = new Pen(Color.FromArgb((int)(alpha * (34 - i * 5)), botColor), 1.5f + i * 2.2f))
                            {
                                glow.LineJoin = LineJoin.Round;
                                g.DrawPath(glow, path);
                            }
                        }
                        using (SolidBrush glass = new SolidBrush(hover ? Color.FromArgb((int)(alpha * 240), 40, 36, 62) : Color.FromArgb((int)(alpha * 232), 14, 12, 26)))
                            g.FillPath(glass, path);
                        using (Pen border = new Pen(Color.FromArgb((int)(alpha * 235), botColor), 1.8f))
                        {
                            border.LineJoin = LineJoin.Round;
                            g.DrawPath(border, path);
                        }
                    }

                    Color textColor = Readable(botColor);
                    Color nameColor = Readable(SpeechBubbleForm.Mix(botColor, Color.White, 0.15f));
                    int textW = (int)box.Width - InnerX * 2;
                    using (SolidBrush nb = new SolidBrush(Color.FromArgb((int)(alpha * 255), nameColor)))
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)(alpha * 255), textColor)))
                    {
                        Rectangle nr = new Rectangle((int)box.X + InnerX, (int)box.Y + InnerY, textW, nameH + 2);
                        TextRenderer.DrawText(g, botName, nameFont, nr, nb.Color,
                            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                        Rectangle tr = new Rectangle(nr.X, nr.Bottom + 4, textW, (int)box.Bottom - InnerY - (nr.Bottom + 4) + 2);
                        TextRenderer.DrawText(g, body, bodyFont, tr, tb.Color,
                            TextFormatFlags.NoPadding | TextFormatFlags.WordBreak);
                    }
                }
                ApplyBitmap(bmp, alpha);
            }
        }

        private static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private void ApplyBitmap(Bitmap bmp, float alpha)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                oldBitmap = Native.SelectObject(memDc, hBitmap);
                Native.SIZE size = new Native.SIZE(bmp.Width, bmp.Height);
                Native.POINT src = new Native.POINT(0, 0);
                Native.POINT dst = new Native.POINT(Left, Top);
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = Native.AC_SRC_OVER;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = Native.AC_SRC_ALPHA;
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                if (hBitmap != IntPtr.Zero)
                {
                    Native.SelectObject(memDc, oldBitmap);
                    Native.DeleteObject(hBitmap);
                }
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }

    internal class BubbleForm : Form
    {
        private const int Canvas = 104;
        private const float Threshold = 0.002f;
        private AudioWatcher audio = new AudioWatcher();
        private System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private Random rng = new Random();

        private float level = 0f, prevLevel = 0f, phase = 0f, talkEnergy = 0f;
        private float ripple1 = 0f, ripple2 = 0.5f;
        // 3D sphere gaze angles (radians) with smooth cubic ease-in-out transitions
        private float yaw = 0.12f, pitch = -0.12f;
        private float startYaw = 0.12f, startPitch = -0.12f;
        private float targetYaw = 0f, targetPitch = -0.08f;
        private DateTime gazeStart = DateTime.UtcNow;
        private double gazeDurationSec = 1.0;
        private float hopVel = 0f, hopY = 0f;

        private DateTime nextBlink = DateTime.UtcNow.AddSeconds(3.0), blinkUntil = DateTime.MinValue;
        private DateTime nextLook = DateTime.UtcNow.AddSeconds(1.8);
        private DateTime nextTalkShift = DateTime.UtcNow.AddSeconds(1.1);
        private DateTime testUntil = DateTime.MinValue;

        private bool dragging = false, moved = false;
        private Point dragStart, formStart;
        private ToolStripMenuItem miGrok, miAll, miBubbles;
        private SpeechBubbleForm bubble = new SpeechBubbleForm();
        private LatestPoller poller;
        private bool showBubbles = true;
        private Color msgColor = Color.White;
        private float tint = 0f;
        private string lastBotId = "";
        private DateTime lastMsgAt = DateTime.MinValue;
        private const double ClickWindowSec = 15.0;
        private Color voiceColor = Color.White, voiceTargetColor = Color.White;
        private bool haveVoiceMessage = false;
        private DateTime voiceMessageAt = DateTime.MinValue;
        private DateTime lastTalkAt = DateTime.MinValue, lastVoiceTick = DateTime.MinValue;
        private float voiceTint = 0f;

        public BubbleForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(Canvas, Canvas);
            Text = "Grok Orb";

            ContextMenuStrip menu = new ContextMenuStrip();
            miGrok = new ToolStripMenuItem("Audio: Grok Bot only", null, OnGrok);
            miAll = new ToolStripMenuItem("Audio: All system audio", null, OnAll);
            miGrok.Checked = true;
            menu.Items.Add(miGrok);
            menu.Items.Add(miAll);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Test animation (3s)", null, OnTest));
            miBubbles = new ToolStripMenuItem("Show message bubbles", null, OnToggleBubbles);
            miBubbles.Checked = showBubbles;
            menu.Items.Add(miBubbles);
            ToolStripMenuItem look = new ToolStripMenuItem("Look");
            miLookOrb = new ToolStripMenuItem("Orb", null, OnLookOrb);
            miLookLogo = new ToolStripMenuItem("Corgi Grok logo", null, OnLookLogo);
            miLookOrb.Checked = true;
            look.DropDownItems.Add(miLookOrb);
            look.DropDownItems.Add(miLookLogo);
            menu.Items.Add(look);
            menu.Items.Add(new ToolStripMenuItem("Reset to bottom-right", null, OnReset));
            menu.Items.Add(new ToolStripMenuItem("Settings", null, OnSettings));
            menu.Items.Add(new ToolStripMenuItem("Exit", null, OnExit));
            ContextMenuStrip = menu;

            MouseDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseUp += OnMouseUp;

            timer.Interval = 33;
            timer.Tick += OnTick;
            Load += delegate
            {
                ResetPosition();
                RenderFrame();
                timer.Start();
                poller = new LatestPoller(this, OnLatestMessage);
                poller.Seen = RememberVoiceMessage;
                poller.Start();
            };
            bubble.Clicked = OpenBotChat;
            LocationChanged += delegate { bubble.Follow(Bounds); };
            FormClosed += delegate
            {
                if (poller != null) poller.Stop();
                bubble.Close();
                if (logo != null) { logo.Dispose(); logo = null; }
                if (logoHalo != null) { logoHalo.Dispose(); logoHalo = null; }
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x00080000 | 0x08000000 | 0x00000080;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        private void ResetPosition()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Canvas - 82, wa.Bottom - Canvas + 4);
        }

        private void OnGrok(object s, EventArgs e) { audio.AllSystemAudio = false; miGrok.Checked = true; miAll.Checked = false; }
        private void OnAll(object s, EventArgs e) { audio.AllSystemAudio = true; miGrok.Checked = false; miAll.Checked = true; }
        private void OnTest(object s, EventArgs e) { testUntil = DateTime.UtcNow.AddSeconds(3); }
        private void OnReset(object s, EventArgs e) { ResetPosition(); RenderFrame(); }
        private void OnExit(object s, EventArgs e) { Close(); }

        private void OnSettings(object s, EventArgs e)
        {
            using (SetupForm setup = new SetupForm())
            {
                if (setup.ShowDialog() != DialogResult.OK) return;
            }
            ReloadHub();
        }

        private void ReloadHub()
        {
            if (poller != null) poller.Stop();
            poller = new LatestPoller(this, OnLatestMessage);
            poller.Seen = RememberVoiceMessage;
            poller.Start();
        }

        private bool useLogo = false;
        private ToolStripMenuItem miLookOrb, miLookLogo;
        private Bitmap logo, logoHalo;

        private void OnLookOrb(object s, EventArgs e) { SetLook(false); }
        private void OnLookLogo(object s, EventArgs e) { SetLook(true); }

        private void SetLook(bool showLogo)
        {
            if (showLogo && logo == null)
            {
                logo = LoadImage("GrokOrb.corgi-logo.png");
                logoHalo = LoadImage("GrokOrb.corgi-halo.png");
            }
            useLogo = showLogo;
            miLookOrb.Checked = !showLogo;
            miLookLogo.Checked = showLogo;
            RenderFrame();
        }

        private static Bitmap LoadImage(string name)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null) throw new InvalidOperationException("Missing embedded image: " + name);
                using (Image img = Image.FromStream(stream))
                    return new Bitmap(img);
            }
        }

        private static void DrawLogoImage(Graphics g, Bitmap img, float size, ImageAttributes attr)
        {
            float h = size / 2f;
            PointF[] dest = new PointF[] { new PointF(-h, -h), new PointF(h, -h), new PointF(-h, h) };
            g.DrawImage(img, dest, new RectangleF(0, 0, img.Width, img.Height), GraphicsUnit.Pixel, attr);
        }

        private static void DrawLogoMask(Graphics g, Bitmap img, float size, Color color, float alpha)
        {
            if (alpha <= 0.005f) return;
            alpha = Math.Min(1f, alpha);
            ColorMatrix m = new ColorMatrix(new float[][] {
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, alpha, 0 },
                new float[] { color.R / 255f, color.G / 255f, color.B / 255f, 0, 1 }
            });
            using (ImageAttributes attr = new ImageAttributes())
            {
                attr.SetColorMatrix(m);
                attr.SetWrapMode(WrapMode.TileFlipXY);
                DrawLogoImage(g, img, size, attr);
            }
        }

        private void DrawLogo(Graphics g, float cx, float cy, float scale, float squash, float tilt,
                              float displayTint, Color displayColor, float amp)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(tilt);
            g.ScaleTransform(1f + squash, 1f - squash);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighQuality;

            const float size = 64f;
            float d = size * scale;
            float hd = d * logoHalo.Width / logo.Width;
            float shimmer = 0.85f + 0.15f * (float)Math.Sin(phase * 2.4);
            float talkHalo = talkEnergy > 0.03f ? Math.Min(1f, (0.45f + 0.40f * amp) * talkEnergy * shimmer) : 0f;
            Color haloColor = SpeechBubbleForm.Mix(Color.White, displayColor, displayTint);
            float haloAlpha = Math.Max(talkHalo, displayTint * 0.9f);
            DrawLogoMask(g, logoHalo, hd, haloColor, haloAlpha);

            using (ImageAttributes attr = new ImageAttributes())
            {
                attr.SetWrapMode(WrapMode.TileFlipXY);
                DrawLogoImage(g, logo, d, attr);
            }
            // Subtle wash keeps the emblem recognizable.
            DrawLogoMask(g, logo, d, displayColor, 0.16f * displayTint);
            g.Restore(st);
        }

        private void OnToggleBubbles(object s, EventArgs e)
        {
            showBubbles = !showBubbles;
            miBubbles.Checked = showBubbles;
            if (!showBubbles) bubble.HideNow();
        }

        private void RememberVoiceMessage(LatestMsg m)
        {
            DateTime now = DateTime.UtcNow;
            DateTime at = now;
            if (m.Ts != 0)
            {
                try { at = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(m.Ts); }
                catch (ArgumentOutOfRangeException) { at = DateTime.MinValue; }
                if (at > now) at = now;
            }
            voiceTargetColor = SpeechBubbleForm.ParseHex(KnownBots.Color(m.BotId));
            if (voiceTint <= 0f) voiceColor = voiceTargetColor;
            voiceMessageAt = at;
            haveVoiceMessage = true;
        }

        private void UpdateVoiceTint(DateTime now, bool speaking)
        {
            double dt = lastVoiceTick == DateTime.MinValue ? 0.033 : (now - lastVoiceTick).TotalSeconds;
            lastVoiceTick = now;
            if (dt < 0) dt = 0;
            if (dt > 0.25) dt = 0.25;
            if (speaking) lastTalkAt = now;

            bool recent = haveVoiceMessage && (now - voiceMessageAt).TotalMinutes <= 10.0;
            // Bridge short pauses between words; fully faded about 1 s after audio stops.
            bool on = recent && (now - lastTalkAt).TotalSeconds < 0.25;
            if (on) voiceTint = Math.Min(1f, voiceTint + (float)(dt / 0.40));
            else voiceTint = Math.Max(0f, voiceTint - (float)(dt / 0.75));
            voiceColor = SpeechBubbleForm.Mix(voiceColor, voiceTargetColor, (float)Math.Min(1.0, dt / 0.25));
        }

        private void OnLatestMessage(LatestMsg m)
        {
            lastBotId = m.BotId;
            lastMsgAt = DateTime.UtcNow;
            if (!showBubbles) return;
            msgColor = SpeechBubbleForm.ParseHex(m.ColorHex);
            bubble.ShowMessage(m.BotId, m.Name, m.ColorHex, m.Text, Bounds);
        }

        private void OnMouseDown(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragging = true; moved = false;
            dragStart = Cursor.Position; formStart = Location;
        }

        private void OnMouseMove(object s, MouseEventArgs e)
        {
            if (!dragging) return;
            Point c = Cursor.Position;
            int dx = c.X - dragStart.X, dy = c.Y - dragStart.Y;
            if (Math.Abs(dx) > 2 || Math.Abs(dy) > 2) moved = true;
            if (moved) Location = new Point(formStart.X + dx, formStart.Y + dy);
        }

        private void OnMouseUp(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            bool click = dragging && !moved;
            dragging = false;
            if (!click || lastBotId.Length == 0) return;
            if ((DateTime.UtcNow - lastMsgAt).TotalSeconds > ClickWindowSec) return;
            bubble.HideNow();
            OpenBotChat(lastBotId);
        }

        private static void OpenBotChat(string botId)
        {
            if (!KnownBots.IsKnown(botId)) return;
            try
            {
                Process.Start(new ProcessStartInfo("grokbot://app/v1/agent?id=" + Uri.EscapeDataString(KnownBots.Id(botId))) { UseShellExecute = true });
            }
            catch { }
        }

        private void StartGazeTo(DateTime now, float newYaw, float newPitch, double durationSec)
        {
            startYaw = yaw;
            startPitch = pitch;
            targetYaw = newYaw;
            targetPitch = newPitch;
            gazeStart = now;
            gazeDurationSec = durationSec;
        }

        private void PickIdleGaze(DateTime now)
        {
            float ny, np;
            double r = rng.NextDouble();
            if (r < 0.24)
            {
                // Calm look straight toward the user
                ny = (float)(rng.NextDouble() * 0.20 - 0.10);
                np = (float)(rng.NextDouble() * 0.18 - 0.10);
            }
            else if (r < 0.57)
            {
                // Graceful pan to the left hemisphere (up-left, left, or down-left)
                ny = -(float)(0.36 + rng.NextDouble() * 0.44);
                np = (float)(rng.NextDouble() * 0.80 - 0.48);
            }
            else if (r < 0.90)
            {
                // Graceful pan to the right hemisphere (up-right, right, or down-right)
                ny = (float)(0.36 + rng.NextDouble() * 0.44);
                np = (float)(rng.NextDouble() * 0.80 - 0.48);
            }
            else
            {
                // Gentle upward or downward gaze
                ny = (float)(rng.NextDouble() * 0.54 - 0.27);
                np = rng.NextDouble() < 0.65 ? -(float)(0.36 + rng.NextDouble() * 0.22) : (float)(0.24 + rng.NextDouble() * 0.18);
            }

            // Smooth, deliberate transition duration scaled by distance
            double dist = Math.Sqrt((ny - yaw) * (ny - yaw) + (np - pitch) * (np - pitch));
            double dur = 0.65 + Math.Min(0.75, dist * 0.65);
            StartGazeTo(now, ny, np, dur);

            // Calm hold with occasional cozy longer stares
            bool longStare = rng.NextDouble() < 0.30;
            nextLook = now.AddSeconds(dur + (longStare ? (3.6 + rng.NextDouble() * 2.4) : (1.8 + rng.NextDouble() * 2.0)));
        }

        private void OnTick(object s, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            float target;
            if (now < testUntil)
                target = 0.18f + 0.32f * (float)Math.Abs(Math.Sin(phase * 1.9));
            else
                target = audio.GetPeak();

            prevLevel = level;
            if (target > level) level += (target - level) * 0.58f;
            else level += (target - level) * 0.16f;

            bool speaking = level > Threshold;
            float amp = speaking ? Math.Min(1f, (float)Math.Sqrt(level) * 2.2f) : 0f;

            float envTarget = speaking ? (0.4f + 0.6f * amp) : 0f;
            talkEnergy += (envTarget - talkEnergy) * (speaking ? 0.35f : 0.12f);

            // Springy little Grok-Bot-style hop on voice peaks
            float delta = level - prevLevel;
            if (speaking && delta > 0.015f && hopY > -2f)
                hopVel -= Math.Min(3.4f, 1.4f + delta * 14f);
            hopVel += (-hopY * 0.22f);
            hopVel *= 0.74f;
            hopY += hopVel;
            if (hopY < -8f) hopY = -8f;
            if (hopY > 4f) hopY = 4f;

            // Advance expanding ripple rings while speaking
            if (talkEnergy > 0.03f)
            {
                float rSpeed = 0.028f + 0.025f * amp;
                ripple1 = (ripple1 + rSpeed) % 1f;
                ripple2 = (ripple2 + rSpeed) % 1f;
            }

            if (!useLogo)
            {
                // Graceful 3D sphere gaze roaming with cubic ease-in-out
                if (speaking)
                {
                    if (now >= nextTalkShift)
                    {
                        float ny = (float)(rng.NextDouble() * 0.96 - 0.48);
                        float np = (float)(rng.NextDouble() * 0.38 - 0.26);
                        double dur = 0.50 + rng.NextDouble() * 0.35;
                        StartGazeTo(now, ny, np, dur);
                        nextTalkShift = now.AddSeconds(dur + 0.65 + rng.NextDouble() * 1.0);
                    }
                }
                else if (now >= nextLook)
                {
                    PickIdleGaze(now);
                }

                double t = (now - gazeStart).TotalSeconds / Math.Max(0.15, gazeDurationSec);
                if (t < 0.0) t = 0.0;
                if (t > 1.0) t = 1.0;
                // Smoothstep / cubic ease-in-out: gentle acceleration and deceleration
                float ease = (float)(t * t * (3.0 - 2.0 * t));
                // Subtle breathing drift instead of twitchy micro-saccades
                float driftYaw = (float)Math.Sin(phase * 0.14) * 0.025f;
                float driftPitch = (float)Math.Cos(phase * 0.11) * 0.018f;
                yaw = startYaw + (targetYaw - startYaw) * ease + driftYaw;
                pitch = startPitch + (targetPitch - startPitch) * ease + driftPitch;

            }

            UpdateVoiceTint(now, speaking);
            float tintTarget = bubble.Active ? 1f : 0f;
            tint += (tintTarget - tint) * (tintTarget > tint ? 0.16f : 0.06f);
            if (Math.Abs(tintTarget - tint) < 0.004f) tint = tintTarget;
            bubble.Follow(Bounds);

            phase += 0.22f;
            if (phase > 1000f) phase -= 1000f;
            RenderFrame();
        }

        private static void DrawPill(Graphics g, float x, float y, float w, float h, float angleDeg, Brush brush)
        {
            if (w < 1.2f || h < 1.2f) return;
            GraphicsState st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(angleDeg);
            using (GraphicsPath path = new GraphicsPath())
            {
                float d = Math.Min(w, h);
                float hw = w / 2f, hh = h / 2f;
                path.AddArc(-hw, -hh, d, d, 180, 180);
                path.AddArc(-hw, hh - d, d, d, 0, 180);
                path.CloseFigure();
                g.FillPath(brush, path);
            }
            g.Restore(st);
        }

        private static void DrawSphereEye(Graphics g, float rx, float ry, float baseR, float eyeYaw, float eyePitch,
            float wScale, float hScale, float eyeBounce, Brush brush)
        {
            double cyaw = Math.Cos(eyeYaw);
            double syaw = Math.Sin(eyeYaw);
            double cpitch = Math.Cos(eyePitch);
            double spitch = Math.Sin(eyePitch);

            // 3D sphere projection: z > 0 means visible on front hemisphere
            double z = cyaw * cpitch;
            if (z < 0.18) return;

            float x = (float)(syaw * cpitch) * rx * 0.88f;
            float y = (float)(spitch) * ry * 0.88f + eyeBounce;

            // Perspective foreshortening as each eye wraps around the curved orb
            float w = baseR * 0.25f * wScale * (float)Math.Max(0.42, cyaw);
            float h = baseR * 0.56f * hScale * (float)Math.Max(0.55, cpitch);

            // Natural curved-surface tilt (matches reference orb's ~-34 deg when looking up-right, mirrors for left!)
            float surfTilt = (float)(syaw * spitch * 75.0);

            DrawPill(g, x, y, w, h, surfTilt, brush);
        }

        private static void DrawRipple(Graphics g, float cx, float cy, float baseR, float t, float energy, Color color)
        {
            if (energy <= 0.03f) return;
            float alpha = (1f - t) * (1f - t) * 150f * energy;
            if (alpha < 3f) return;
            float rr = baseR + 2f + t * 20f;
            float width = 2.2f * (1f - 0.55f * t);
            using (Pen pen = new Pen(Color.FromArgb((int)Math.Min(255, alpha), color), width))
                g.DrawEllipse(pen, cx - rr, cy - rr, rr * 2, rr * 2);
        }

        private void RenderFrame()
        {
            if (!IsHandleCreated) return;

            DateTime now = DateTime.UtcNow;
            if (now >= nextBlink)
            {
                blinkUntil = now.AddMilliseconds(125);
                bool doubleBlink = rng.NextDouble() < 0.22;
                nextBlink = now.AddSeconds(doubleBlink ? 0.28 : (2.6 + rng.NextDouble() * 2.8));
            }
            bool blinking = now < blinkUntil;

            bool speaking = level > Threshold;
            float amp = speaking ? Math.Min(1f, (float)Math.Sqrt(level) * 2.2f) : 0f;

            float idleFloat = (float)Math.Sin(phase * 0.24) * 1.8f;
            float talkBob = speaking ? (float)Math.Sin(phase * 1.05) * 5.2f * (0.45f + 0.55f * amp) : 0f;
            // Subtle horizontal lean following where the orb is looking
            float gazeLeanX = useLogo ? 0f : yaw * 2.2f;
            float swayX = gazeLeanX + (speaking ? (float)Math.Sin(phase * 0.55) * 2.4f * amp : (float)Math.Sin(phase * 0.16) * 0.7f);

            float waveSquash = speaking ? (float)Math.Sin(phase * 1.65) * 0.11f * amp : 0f;
            float hopSquash = Math.Max(-0.12f, Math.Min(0.12f, hopY * 0.018f));
            float squash = waveSquash + hopSquash;

            float scale = 1f + (speaking ? (0.11f * amp + 0.03f * (float)Math.Sin(phase * 2.1) * amp) : 0f);
            float tilt = (useLogo ? 0f : yaw * 4.5f) + (speaking
                ? (float)Math.Sin(phase * 0.85) * 8.5f * amp
                : (float)Math.Sin(phase * 0.18) * 1.8f);

            float cx = Canvas / 2f + swayX;
            float displayTint = tint;
            Color displayColor = msgColor;
            if (voiceTint > 0f)
            {
                // Keep whichever tint is stronger so the orb doesn't flash white between bubble and voice.
                float v = voiceTint * voiceTint * (3f - 2f * voiceTint);
                displayTint = Math.Max(tint, v);
                if (tint + v > 0f) displayColor = SpeechBubbleForm.Mix(voiceColor, msgColor, tint / (tint + v));
            }
            Color tinted = SpeechBubbleForm.Mix(Color.White, displayColor, 0.82f * displayTint);
            Color rippleColor = SpeechBubbleForm.Mix(Color.White, displayColor, displayTint);
            float cy = Canvas / 2f + idleFloat + talkBob + hopY;
            float baseR = 23f * scale;
            float rx = baseR * (1f + squash);
            float ry = baseR * (1f - squash);

            using (Bitmap bmp = new Bitmap(Canvas, Canvas, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;

                    if (useLogo)
                    {
                        DrawRipple(g, cx, cy, baseR + 9f, ripple1, talkEnergy, rippleColor);
                        DrawRipple(g, cx, cy, baseR + 9f, ripple2, talkEnergy, rippleColor);
                        DrawLogo(g, cx, cy, scale, squash, tilt, displayTint, displayColor, amp);
                    }
                    else
                    {
                        // Expanding voice ripple rings
                        DrawRipple(g, cx, cy, baseR, ripple1, talkEnergy, rippleColor);
                        DrawRipple(g, cx, cy, baseR, ripple2, talkEnergy, rippleColor);

                        // Soft shimmering outer glow when talking
                        if (talkEnergy > 0.03f)
                        {
                            float shimmer = 0.82f + 0.18f * (float)Math.Sin(phase * 2.4);
                            int glowAlpha = (int)Math.Min(135, (48 + 72 * amp) * talkEnergy * shimmer);
                            float grx = rx + 6.5f * talkEnergy * shimmer;
                            float gry = ry + 6.5f * talkEnergy * shimmer;
                            using (SolidBrush glow = new SolidBrush(Color.FromArgb(glowAlpha, rippleColor)))
                                g.FillEllipse(glow, cx - grx, cy - gry, grx * 2, gry * 2);
                        }

                        // Crisp white orb with squash-and-stretch
                        Color orbColor = speaking ? Color.FromArgb(255, tinted) : SpeechBubbleForm.Mix(Color.FromArgb(244, 248, 252), tinted, displayTint);
                        using (SolidBrush body = new SolidBrush(orbColor))
                            g.FillEllipse(body, cx - rx, cy - ry, rx * 2, ry * 2);

                        // 3D-projected pill eyes panning & pivoting across the whole sphere
                        GraphicsState st = g.Save();
                        g.TranslateTransform(cx, cy);
                        g.RotateTransform(tilt);
                        float eyeHScale = blinking ? 0.18f : (1f + (speaking ? 0.10f * amp : 0f));
                        float eyeWScale = blinking ? 1.15f : 1f;
                        float eyeBounce = speaking ? -1.5f * amp * (float)Math.Abs(Math.Sin(phase * 1.1)) : 0f;
                        using (SolidBrush eye = new SolidBrush(Color.FromArgb(255, 10, 10, 12)))
                        {
                            DrawSphereEye(g, rx, ry, baseR, yaw - 0.25f, pitch - 0.04f, eyeWScale, eyeHScale, eyeBounce, eye);
                            DrawSphereEye(g, rx, ry, baseR, yaw + 0.25f, pitch - 0.04f, eyeWScale, eyeHScale, eyeBounce, eye);
                        }
                        g.Restore(st);
                    }
                }

                ApplyBitmap(bmp);
            }
        }

        private void ApplyBitmap(Bitmap bmp)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                oldBitmap = Native.SelectObject(memDc, hBitmap);
                Native.SIZE size = new Native.SIZE(bmp.Width, bmp.Height);
                Native.POINT src = new Native.POINT(0, 0);
                Native.POINT dst = new Native.POINT(Left, Top);
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = Native.AC_SRC_OVER;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = Native.AC_SRC_ALPHA;
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                if (hBitmap != IntPtr.Zero)
                {
                    Native.SelectObject(memDc, oldBitmap);
                    Native.DeleteObject(hBitmap);
                }
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }

    internal class SetupForm : Form
    {
        private readonly TextBox urlBox = new TextBox();
        private readonly Button testBtn = new Button();
        private readonly Button saveBtn = new Button();
        private readonly Label status = new Label();
        private readonly ListBox botsList = new ListBox();
        private List<BotInfo> fetched;
        private int busy;

        public SetupForm()
        {
            Text = "Set up Grok Orb";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ClientSize = new Size(460, 390);
            Font = new Font("Segoe UI", 9.5f);

            Label intro = new Label();
            intro.AutoSize = false;
            intro.Location = new Point(16, 14);
            intro.Size = new Size(428, 48);
            intro.Text = "Paste the hub address from your Grok Bot, then click Test. The orb will load your bot names and colors automatically.";

            Label urlLabel = new Label();
            urlLabel.AutoSize = true;
            urlLabel.Location = new Point(16, 70);
            urlLabel.Text = "Hub address";

            urlBox.Location = new Point(16, 92);
            urlBox.Size = new Size(428, 24);
            urlBox.Text = string.IsNullOrEmpty(OrbConfig.HubUrl) ? "" : OrbConfig.HubUrl;

            testBtn.Text = "Test";
            testBtn.Location = new Point(16, 128);
            testBtn.Size = new Size(100, 30);
            testBtn.Click += OnTest;

            status.AutoSize = false;
            status.Location = new Point(128, 132);
            status.Size = new Size(316, 24);
            status.Text = "Not tested yet.";

            botsList.Location = new Point(16, 170);
            botsList.Size = new Size(428, 150);
            botsList.IntegralHeight = false;

            saveBtn.Text = "Save";
            saveBtn.Location = new Point(248, 338);
            saveBtn.Size = new Size(90, 32);
            saveBtn.Enabled = false;
            saveBtn.Click += OnSave;

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.Location = new Point(354, 338);
            cancel.Size = new Size(90, 32);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;

            Controls.Add(intro);
            Controls.Add(urlLabel);
            Controls.Add(urlBox);
            Controls.Add(testBtn);
            Controls.Add(status);
            Controls.Add(botsList);
            Controls.Add(saveBtn);
            Controls.Add(cancel);
        }

        private void OnTest(object s, EventArgs e)
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            fetched = null;
            saveBtn.Enabled = false;
            botsList.Items.Clear();
            status.Text = "Testing...";
            testBtn.Enabled = false;
            string url = (urlBox.Text ?? "").Trim();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<BotInfo> bots = null;
                string error = null;
                try { bots = OrbConfig.FetchBots(url); }
                catch (Exception ex) { error = ex.Message; }
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke(new Action(delegate { FinishTest(bots, error); }));
                    else
                        Interlocked.Exchange(ref busy, 0);
                }
                catch { Interlocked.Exchange(ref busy, 0); }
            });
        }

        private void FinishTest(List<BotInfo> bots, string error)
        {
            try
            {
                testBtn.Enabled = true;
                if (error != null || bots == null)
                {
                    status.Text = "Test failed.";
                    MessageBox.Show(this, error ?? "Could not load bots from the hub.", "Grok Orb setup",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                fetched = bots;
                foreach (BotInfo b in bots)
                    botsList.Items.Add(b.Name + "  " + b.Color);
                status.Text = bots.Count == 1 ? "Found 1 bot." : "Found " + bots.Count + " bots.";
                saveBtn.Enabled = true;
            }
            finally { Interlocked.Exchange(ref busy, 0); }
        }

        private void OnSave(object s, EventArgs e)
        {
            if (fetched == null || fetched.Count == 0) return;
            try
            {
                OrbConfig.Save((urlBox.Text ?? "").Trim(), fetched);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Grok Orb setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            bool created;
            using (System.Threading.Mutex m = new System.Threading.Mutex(true, "GrokOrb", out created))
            {
                if (!created) return; // already running
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string error;
                if (!OrbConfig.TryLoad(out error))
                {
                    if (!string.IsNullOrEmpty(error))
                        MessageBox.Show(error, "Grok Orb configuration", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    using (SetupForm setup = new SetupForm())
                    {
                        if (setup.ShowDialog() != DialogResult.OK) return;
                    }
                    if (!OrbConfig.TryLoad(out error))
                    {
                        MessageBox.Show(error ?? "Setup did not save a configuration.", "Grok Orb configuration",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                }
                Application.Run(new BubbleForm());
            }
        }
    }
}
