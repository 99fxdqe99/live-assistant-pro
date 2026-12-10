using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;

using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

namespace LiveAssistantPro
{
    internal static class NativeWin32
    {
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("winmm.dll", CharSet = CharSet.Auto)]
        public static extern int mciSendString(string command, StringBuilder returnString, int returnSize, IntPtr hwndCallback);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct WAVEOUTCAPS
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szPname;
            public uint dwFormats;
            public ushort wChannels;
            public ushort wReserved1;
            public uint dwSupport;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [DllImport("winmm.dll", CharSet = CharSet.Auto)]
        private static extern uint waveOutGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Auto)]
        private static extern uint waveOutGetDevCaps(IntPtr uDeviceID, out WAVEOUTCAPS pwoc, uint cbwoc);

        [DllImport("winmm.dll")]
        public static extern int waveOutOpen(out IntPtr hWaveOut, int uDeviceID, ref WAVEFORMATEX lpFormat, IntPtr dwCallback, IntPtr dwInstance, int dwFlags);

        [DllImport("winmm.dll")]
        public static extern int waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);

        [DllImport("winmm.dll")]
        public static extern int waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);

        [DllImport("winmm.dll")]
        public static extern int waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);

        [DllImport("winmm.dll")]
        public static extern int waveOutReset(IntPtr hWaveOut);

        [DllImport("winmm.dll")]
        public static extern int waveOutClose(IntPtr hWaveOut);

        [DllImport("winmm.dll")]
        private static extern uint waveInGetNumDevs();

        [DllImport("winmm.dll")]
        private static extern int waveInOpen(out IntPtr hWaveIn, int uDeviceID, ref WAVEFORMATEX lpFormat, IntPtr dwCallback, IntPtr dwInstance, int dwFlags);

        [DllImport("winmm.dll")]
        private static extern int waveInPrepareHeader(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);

        [DllImport("winmm.dll")]
        private static extern int waveInAddBuffer(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);

        [DllImport("winmm.dll")]
        private static extern int waveInStart(IntPtr hWaveIn);

        [DllImport("winmm.dll")]
        private static extern int waveInReset(IntPtr hWaveIn);

        [DllImport("winmm.dll")]
        private static extern int waveInUnprepareHeader(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);

        [DllImport("winmm.dll")]
        private static extern int waveInClose(IntPtr hWaveIn);

        public static int SampleMicPeakOnce()
        {
            if (waveInGetNumDevs() == 0) return 0;
            WAVEFORMATEX fmt = new WAVEFORMATEX { wFormatTag = 1, nChannels = 1, nSamplesPerSec = 16000, wBitsPerSample = 16, nBlockAlign = 2, nAvgBytesPerSec = 32000, cbSize = 0 };
            IntPtr hWaveIn = IntPtr.Zero;
            if (waveInOpen(out hWaveIn, -1, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) return 0;

            int bufLen = 1600; // 50ms
            IntPtr pBuf = Marshal.AllocHGlobal(bufLen);
            IntPtr pHdr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WAVEHDR)));
            try
            {
                WAVEHDR hdr = new WAVEHDR { lpData = pBuf, dwBufferLength = (uint)bufLen };
                Marshal.StructureToPtr(hdr, pHdr, false);
                waveInPrepareHeader(hWaveIn, pHdr, Marshal.SizeOf(typeof(WAVEHDR)));
                waveInAddBuffer(hWaveIn, pHdr, Marshal.SizeOf(typeof(WAVEHDR)));
                waveInStart(hWaveIn);
                Thread.Sleep(55);
                waveInReset(hWaveIn);
                for (int w = 0; w < 10; w++)
                {
                    if (waveInUnprepareHeader(hWaveIn, pHdr, Marshal.SizeOf(typeof(WAVEHDR))) != 33) break;
                    Thread.Sleep(5);
                }

                byte[] raw = new byte[bufLen];
                Marshal.Copy(pBuf, raw, 0, bufLen);
                int peak = 0;
                for (int i = 0; i + 1 < bufLen; i += 2)
                {
                    int v = Math.Abs((int)BitConverter.ToInt16(raw, i));
                    if (v > peak) peak = v;
                }
                return peak;
            }
            catch { return 0; }
            finally
            {
                waveInClose(hWaveIn);
                Marshal.FreeHGlobal(pHdr);
                Marshal.FreeHGlobal(pBuf);
            }
        }

        public static List<string> GetOutputDevices()
        {
            var list = new List<string>();
            uint count = waveOutGetNumDevs();
            for (uint i = 0; i < count; i++)
            {
                WAVEOUTCAPS caps;
                if (waveOutGetDevCaps((IntPtr)i, out caps, (uint)Marshal.SizeOf(typeof(WAVEOUTCAPS))) == 0)
                    list.Add(caps.szPname);
            }
            return list;
        }

        public static void ApplyPcm16Gain(byte[] src, int offset, byte[] dst, int len, float gain)
        {
            if (Math.Abs(gain - 1.0f) <= 0.01f)
            {
                System.Buffer.BlockCopy(src, offset, dst, 0, len);
                return;
            }
            for (int i = 0; i + 1 < len; i += 2)
            {
                short s = (short)(src[offset + i] | (src[offset + i + 1] << 8));
                int v = (int)(s * gain);
                if (v > 32767) v = 32767;
                else if (v < -32768) v = -32768;
                dst[i] = (byte)(v & 0xFF);
                dst[i + 1] = (byte)((v >> 8) & 0xFF);
            }
        }

        public static void PlayWavBytesToDevice(byte[] wavBytes, int deviceId, float gain = 1.0f)
        {
            if (wavBytes == null || wavBytes.Length < 44) return;
            int pos = 12;
            WAVEFORMATEX fmt = new WAVEFORMATEX();
            int dataOffset = -1, dataLen = 0;
            bool hasFmt = false;

            while (pos + 8 <= wavBytes.Length)
            {
                string chunkId = Encoding.ASCII.GetString(wavBytes, pos, 4);
                int chunkSize = BitConverter.ToInt32(wavBytes, pos + 4);
                pos += 8;
                if (chunkId == "fmt " && pos + 16 <= wavBytes.Length)
                {
                    fmt.wFormatTag = BitConverter.ToUInt16(wavBytes, pos);
                    fmt.nChannels = BitConverter.ToUInt16(wavBytes, pos + 2);
                    fmt.nSamplesPerSec = BitConverter.ToUInt32(wavBytes, pos + 4);
                    fmt.nAvgBytesPerSec = BitConverter.ToUInt32(wavBytes, pos + 8);
                    fmt.nBlockAlign = BitConverter.ToUInt16(wavBytes, pos + 12);
                    fmt.wBitsPerSample = BitConverter.ToUInt16(wavBytes, pos + 14);
                    fmt.cbSize = 0;
                    hasFmt = true;
                }
                else if (chunkId == "data")
                {
                    dataOffset = pos;
                    dataLen = (chunkSize <= 0 || chunkSize > wavBytes.Length - pos) ? (wavBytes.Length - pos) : chunkSize;
                    break;
                }
                if (chunkSize < 0) break;
                pos += chunkSize + (chunkSize % 2);
            }

            if (!hasFmt || dataOffset < 0 || dataLen <= 0) return;

            IntPtr hWaveOut = IntPtr.Zero;
            if (waveOutOpen(out hWaveOut, deviceId, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0)
            {
                if (deviceId == -1 || waveOutOpen(out hWaveOut, -1, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) return;
            }

            IntPtr pData = Marshal.AllocHGlobal(dataLen);
            IntPtr pHdr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WAVEHDR)));
            try
            {
                if (Math.Abs(gain - 1.0f) > 0.01f && fmt.wBitsPerSample == 16)
                {
                    byte[] boosted = new byte[dataLen];
                    ApplyPcm16Gain(wavBytes, dataOffset, boosted, dataLen, gain);
                    Marshal.Copy(boosted, 0, pData, dataLen);
                }
                else
                {
                    Marshal.Copy(wavBytes, dataOffset, pData, dataLen);
                }
                WAVEHDR hdr = new WAVEHDR { lpData = pData, dwBufferLength = (uint)dataLen };
                Marshal.StructureToPtr(hdr, pHdr, false);

                waveOutPrepareHeader(hWaveOut, pHdr, Marshal.SizeOf(typeof(WAVEHDR)));
                waveOutWrite(hWaveOut, pHdr, Marshal.SizeOf(typeof(WAVEHDR)));

                int ms = (int)((double)dataLen / Math.Max(1, fmt.nAvgBytesPerSec) * 1000.0) + 100;
                Thread.Sleep(ms);
                for (int d = 0; d < 20; d++)
                {
                    var curHdr = (WAVEHDR)Marshal.PtrToStructure(pHdr, typeof(WAVEHDR));
                    if ((curHdr.dwFlags & 1) != 0) break;
                    Thread.Sleep(25);
                }
                waveOutReset(hWaveOut);
                for (int w = 0; w < 10; w++)
                {
                    if (waveOutUnprepareHeader(hWaveOut, pHdr, Marshal.SizeOf(typeof(WAVEHDR))) != 33) break;
                    Thread.Sleep(30);
                }
            }
            finally
            {
                waveOutReset(hWaveOut);
                waveOutClose(hWaveOut);
                Marshal.FreeHGlobal(pHdr);
                Marshal.FreeHGlobal(pData);
            }
        }
    }

    public class RectData
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public System.Drawing.Rectangle ToRect() { return Width > 10 && Height > 10 ? new System.Drawing.Rectangle(X, Y, Width, Height) : System.Drawing.Rectangle.Empty; }
        public static RectData FromRect(System.Drawing.Rectangle r) { return new RectData { X = r.X, Y = r.Y, Width = r.Width, Height = r.Height }; }
    }

    public class AppConfig
    {
        public RectData ChatRect { get; set; }
        public RectData GiftRect { get; set; }
        public RectData TimerRect { get; set; }
        public RectData RankRect { get; set; }
        public int VipMinLevel { get; set; }
        public bool SpeakEnabled { get; set; }
        public bool ShowFrames { get; set; }
        public bool Topmost { get; set; }
        public bool HighContrastFilter { get; set; }
        public bool MonitorOn { get; set; }
        public bool BgmEnabled { get; set; }
        public bool MicDucking { get; set; }
        public int VoiceSelectedIndex { get; set; }
        public int LiveDevId { get; set; }
        public int MonitorDevId { get; set; }
        public string VipTpl { get; set; }
        public string GuestTpl { get; set; }
        public string FollowTpl { get; set; }
        public string GiftTpl { get; set; }
        public string KeywordRules { get; set; }
        public string LlmApiUrl { get; set; }
        public string LlmApiKey { get; set; }
        public string LlmModel { get; set; }
        public string LlmPersona { get; set; }
        public string FishApiKey { get; set; }
        public string FishModelId { get; set; }
        public string FishModelId2 { get; set; }
        public string FishExcitedModelId { get; set; }
        public string GptSovitsUrl { get; set; }
        public string GptSovitsRefWav { get; set; }
        public string GptSovitsRefText { get; set; }
        public string GptSovitsUrl2 { get; set; }
        public string GptSovitsRefWav2 { get; set; }
        public string GptSovitsRefText2 { get; set; }

        public AppConfig()
        {
            VipMinLevel = 35;
            SpeakEnabled = true;
            ShowFrames = true;
            Topmost = true;
            HighContrastFilter = true;
            MonitorOn = true;
            BgmEnabled = true;
            MicDucking = true;
            VoiceSelectedIndex = 0;
            LiveDevId = 0;
            MonitorDevId = 0;
            VipTpl = "热烈欢迎{level}级大哥{name}驾到！";
            GuestTpl = "欢迎{name}";
            FollowTpl = "感谢{name}的关注！点点亮灯牌不迷路！";
            GiftTpl = "感谢{name}老板送出的{gift}！";
            KeywordRules = "怎么玩|咋玩|怎么弄=>点屏幕下方小星星或送出小心心即可助力参战！\r\n哪里人|哪的=>主播来自五湖四海老铁的家乡，点点关注不迷路！\r\n加群|粉丝团=>点左上角头像旁的粉丝团灯牌就能加入大家庭！";
            LlmApiUrl = "https://api.deepseek.com/v1/chat/completions";
            LlmApiKey = "";
            LlmModel = "deepseek-chat";
            LlmPersona = "你是一个热情幽默的抖音直播助播，用简短口语（15字以内）自然接话，不要照读观众原话。";
            FishApiKey = "";
            FishModelId = "";
            FishModelId2 = "";
            FishExcitedModelId = "";
            GptSovitsUrl = "http://127.0.0.1:9880";
            GptSovitsRefWav = "";
            GptSovitsRefText = "";
            GptSovitsUrl2 = "";
            GptSovitsRefWav2 = "";
            GptSovitsRefText2 = "";
        }
    }

    public class SpeechTask
    {
        public bool DirectReply;
        public bool UseWav;
        public string WavDir;
        public string WavKeyword;
        public string ExactWavPath;
        public string SpeakText;
        public string FallbackSpeakText;
        public DateTime ExpiresAtUtc;
        public bool Excited;
    }

    public class VoiceEntry
    {
        public string Label;
        public string Engine; // "local", "edge", "clone"
        public int LocalIdx;
        public string VoiceKey;
    }

    public class ViewerProfile
    {
        public int Visits { get; set; }
        public DateTime LastSeenUtc { get; set; }
        public string LastGift { get; set; }
        public DateTime LastGiftUtc { get; set; }
        public string LastChatText { get; set; }
        public DateTime LastChatLocal { get; set; }
        public string LastReplyText { get; set; }
        public string LastProvince { get; set; }
        public DateTime LastProvinceLocal { get; set; }
        public DateTime FirstSeenLocal { get; set; }
    }

    // Nicknames are exactly what OCR sees. Keep the history under the Windows user profile.
    internal sealed class ViewerMemory
    {
        private readonly string _path;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private readonly Dictionary<string, ViewerProfile> _profiles;
        private readonly object _memLock = new object();
        private bool _canSave = true;
        public bool SaveFailed { get; private set; }

        public ViewerMemory(string path)
        {
            _path = path;
            _profiles = new Dictionary<string, ViewerProfile>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(_path))
                {
                    var saved = _json.Deserialize<Dictionary<string, ViewerProfile>>(File.ReadAllText(_path, Encoding.UTF8));
                    if (saved == null) throw new InvalidDataException("Viewer profile file is empty.");
                    foreach (var entry in saved.Where(item => item.Value != null))
                        _profiles[entry.Key] = entry.Value;
                }
            }
            catch
            {
                _canSave = false;
                SaveFailed = true;
            }
        }

        public ViewerProfile Visit(string viewer, DateTime now)
        {
            lock (_memLock)
            {
                ViewerProfile profile;
                if (!_profiles.TryGetValue(viewer, out profile))
                {
                    profile = new ViewerProfile();
                    _profiles.Add(viewer, profile);
                }
                profile.Visits++;
                profile.LastSeenUtc = now;
                if (profile.FirstSeenLocal == DateTime.MinValue) profile.FirstSeenLocal = DateTime.Now;
                Save();
                return profile;
            }
        }

        public ViewerProfile Find(string viewer)
        {
            lock (_memLock)
            {
                ViewerProfile profile;
                return _profiles.TryGetValue(viewer, out profile) ? profile : new ViewerProfile();
            }
        }

        public void RememberGift(string viewer, string gift, DateTime now)
        {
            lock (_memLock)
            {
                ViewerProfile profile;
                if (!_profiles.TryGetValue(viewer, out profile))
                {
                    profile = new ViewerProfile();
                    _profiles.Add(viewer, profile);
                }
                profile.LastGift = gift;
                profile.LastGiftUtc = now;
                Save();
            }
        }

        public void RememberChat(string viewer, string chatText, string replyText, DateTime localNow)
        {
            if (string.IsNullOrWhiteSpace(viewer) || string.IsNullOrWhiteSpace(chatText)) return;
            lock (_memLock)
            {
                ViewerProfile profile;
                if (!_profiles.TryGetValue(viewer, out profile))
                {
                    profile = new ViewerProfile();
                    _profiles.Add(viewer, profile);
                }
                profile.LastChatText = chatText;
                profile.LastChatLocal = localNow;
                if (!string.IsNullOrEmpty(replyText)) profile.LastReplyText = replyText;
                Save();
            }
        }

        public void RememberTeam(string viewer, string province, DateTime localNow)
        {
            if (string.IsNullOrWhiteSpace(viewer) || string.IsNullOrWhiteSpace(province)) return;
            lock (_memLock)
            {
                ViewerProfile profile;
                if (!_profiles.TryGetValue(viewer, out profile))
                {
                    profile = new ViewerProfile();
                    _profiles.Add(viewer, profile);
                }
                if (profile.FirstSeenLocal == DateTime.MinValue) profile.FirstSeenLocal = localNow;
                profile.LastProvince = province;
                profile.LastProvinceLocal = localNow;
                Save();
            }
        }

        private void Save()
        {
            if (!_canSave) return;
            string temporary = _path + ".tmp";
            try
            {
                while (_profiles.Count > 5000)
                {
                    var oldest = _profiles.OrderBy(item => item.Value.LastSeenUtc > item.Value.LastGiftUtc
                        ? item.Value.LastSeenUtc : item.Value.LastGiftUtc).First();
                    _profiles.Remove(oldest.Key);
                }
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path));
                File.WriteAllText(temporary, _json.Serialize(_profiles), Encoding.UTF8);
                if (File.Exists(_path)) File.Replace(temporary, _path, null);
                else File.Move(temporary, _path);
                SaveFailed = false;
            }
            catch { SaveFailed = true; }
        }
    }

    public class EdgeSpeech
    {
        public string Text;
        public string Voice;
        public bool Excited;
    }

    public class Program
    {
        private static readonly string BaseDir = AppDomain.CurrentDomain.BaseDirectory;
        private static readonly string ConfigPath = System.IO.Path.Combine(BaseDir, "config.json");
        private static readonly string WelcomeDir = System.IO.Path.Combine(BaseDir, "voices", "welcome");
        private static readonly string GiftDir = System.IO.Path.Combine(BaseDir, "voices", "gift");
        private static readonly string BgmDir = System.IO.Path.Combine(BaseDir, "voices", "bgm");
        private static readonly string Voice2Root = System.IO.Path.Combine(BaseDir, "voices", "voice_bank_2");
        private static readonly string MassiveVoice2Root = System.IO.Path.Combine(BaseDir, "voices", "声线2_海量精品词库");
        private static readonly string EmotionDir = System.IO.Path.Combine(BaseDir, "voices", "voice_bank_2", "05_情绪音效");
        private static readonly string NameDbPath = System.IO.Path.Combine(BaseDir, "voices", "人名学习库.txt");
        private static readonly object _nameDbLock = new object();
        private static int _noGiftStreak = 0;
        private static DateTime _lastMoodGiftAt = DateTime.UtcNow;
        private static int _moodLevel = 0; // -1=小失落委屈, 0=日常, 1=开心大笑
        private static int _speechTurnCount = 0;
        private static readonly Queue<string> _recentSpokenPhrases = new Queue<string>();
        private static readonly object _spokenFilesLock = new object();
        private static readonly object _recentGiftsLock = new object();
        private static readonly object _teamsLock = new object();
        private static readonly object _cooldownLock = new object();
        private static readonly object _rngLock = new object();
        private static readonly Random _rng = new Random();
        private static int NextRand(int maxExclusive) { lock (_rngLock) return _rng.Next(maxExclusive); }
        private static int NextRand(int minInclusive, int maxExclusive) { lock (_rngLock) return _rng.Next(minInclusive, maxExclusive); }
        private static readonly HashSet<string> _sessionSpokenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static DateTime _lastMatchTalkAt = DateTime.UtcNow;
        private static DateTime _lastColdTalkAt = DateTime.UtcNow;
        private static DateTime _nextTimeShoutoutAtUtc = DateTime.UtcNow.AddMinutes(NextRand(15, 76));

        public static string CheckRandomTimeShoutout(DateTime nowUtc)
        {
            if (!_cfg.SpeakEnabled || nowUtc < _nextTimeShoutoutAtUtc) return null;
            bool roomHasPeople = !ActiveViewers.IsEmpty || _rankBoard.Count > 0 || _playerTeams.Count > 0 || _observedDonorRanks.Count > 0;
            if (!roomHasPeople) return null;
            if (!DirectReplies.IsEmpty || !VisitorWelcomes.IsEmpty || !SupporterWelcomes.IsEmpty) return null;
            if (Volatile.Read(ref _pendingGiftSpeech) != null || _speechActive) return null;
            int nextMin = NextRand(15, 76);
            _nextTimeShoutoutAtUtc = nowUtc.AddMinutes(nextMin);
            DateTime nowLocal = DateTime.Now;
            string period = nowLocal.Hour < 6 ? "凌晨" : nowLocal.Hour < 12 ? "上午" : nowLocal.Hour < 14 ? "中午" : nowLocal.Hour < 18 ? "下午" : "晚上";
            int h12 = nowLocal.Hour == 0 ? 12 : (nowLocal.Hour > 12 ? nowLocal.Hour - 12 : nowLocal.Hour);
            string timeStr = nowLocal.Minute == 0
                ? string.Format("{0}{1}点整", period, h12)
                : string.Format("{0}{1}点{2:D2}分", period, h12, nowLocal.Minute);
            string remainPart = _lastTimerSec > 0
                ? string.Format("，本局还剩{0}分{1}秒", _lastTimerSec / 60, _lastTimerSec % 60)
                : "";
            string[] tpls = new[]
            {
                string.Format("现在是北京时间{0}{1}了！大哥大姐们赶紧冲起来，趁着这波热度给自己的家乡战队把票顶上去！", timeStr, remainPart),
                string.Format("家人们，现在已经是北京时间{0}{1}啦！还没上车的大哥大姐赶紧点下方小手柄选好省份，趁现在一起冲进前三！", timeStr, remainPart),
                string.Format("报个时，现在北京时间{0}{1}了！兄弟姐妹们手别停，免费点赞加助力，把咱们省队排面拉满！", timeStr, remainPart),
                string.Format("现在是北京时间{0}{1}冲刺时刻！大哥大姐们趁着这会儿热闹赶紧冲起来，把榜一抢下来！", timeStr, remainPart)
            };
            string msg = tpls[NextRand(tpls.Length)];
            AppendLog(string.Format("[🕒 北京时间报时] {0}（下次约 {1} 分钟后）", msg, nextMin), "#64D2FF");
            EnqueueSpeech(new SpeechTask
            {
                DirectReply = true,
                UseWav = true,
                WavDir = PickExistingSceneDir("04_高情商暗示上票催票", "01_日常回复"),
                SpeakText = msg,
                ExpiresAtUtc = nowUtc.AddSeconds(35)
            }, 0);
            return msg;
        }

        private static bool IsRecentlySpoken(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            lock (_recentSpokenPhrases) { return _recentSpokenPhrases.Contains(text); }
        }

        private static void RememberSpoken(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            lock (_recentSpokenPhrases)
            {
                _recentSpokenPhrases.Enqueue(text);
                while (_recentSpokenPhrases.Count > 45) _recentSpokenPhrases.Dequeue();
            }
        }

        private static AppConfig _cfg = new AppConfig();
        private static OcrEngine _ocr;
        private static readonly List<VoiceInformation> _localVoices = new List<VoiceInformation>();
        private static readonly List<VoiceEntry> _voiceEntries = new List<VoiceEntry>();
        private static List<string> _audioDevices = new List<string>();

        private static readonly ConcurrentQueue<SpeechTask> _qHigh = new ConcurrentQueue<SpeechTask>();
        private static readonly ConcurrentQueue<SpeechTask> _qMed = new ConcurrentQueue<SpeechTask>();
        private static readonly ConcurrentQueue<SpeechTask> _qNormal = new ConcurrentQueue<SpeechTask>();
        private static readonly ConcurrentQueue<EdgeSpeech> _edgeQueue = new ConcurrentQueue<EdgeSpeech>();
        private static volatile bool _stopWorker = false;
        private static DateTime _lastMicTalkTime = DateTime.MinValue;

        private static int _statGuests = 0, _statDepartures = 0, _statVips = 0, _statGifts = 0;
        private static int _statLlmCalls = 0, _statPromptTokens = 0, _statCacheHitTokens = 0, _statCompletionTokens = 0;

        private static void SetMsgUi(string text, string hex)
        {
            if (_lblMsg == null) return;
            if (_lblMsg.Dispatcher.CheckAccess()) { _lblMsg.Text = text; _lblMsg.Foreground = HexBrush(hex); }
            else _lblMsg.Dispatcher.BeginInvoke(new Action(() => { _lblMsg.Text = text; _lblMsg.Foreground = HexBrush(hex); }));
        }

        private static void SetSuggestUi(string text)
        {
            if (_lblSuggest == null) return;
            if (_lblSuggest.Dispatcher.CheckAccess()) _lblSuggest.Text = text;
            else _lblSuggest.Dispatcher.BeginInvoke(new Action(() => _lblSuggest.Text = text));
        }

        private static void UpdateStatsText()
        {
            if (_mainWin == null || _lblStats == null) return;
            _mainWin.Dispatcher.BeginInvoke(new Action(() =>
            {
                _lblStats.Text = string.Format("进房: {0} · 离房: {1} · 大哥: {2} · 礼物: {3}", _statGuests, _statDepartures, _statVips, _statGifts);
                if (_lblTokens != null)
                {
                    int totalTok = _statPromptTokens + _statCompletionTokens;
                    _lblTokens.Text = string.Format("🧠 AI大脑: 已调用 {0} 次 · 累计 {1} Token (缓存命中 {2})",
                        _statLlmCalls, totalTok, _statCacheHitTokens);
                }
            }));
        }

        private static void EnqueueSpeech(SpeechTask task, int priority) // 2=High(插队最前), 1=Med(大哥), 0=Normal(路人)
        {
            if (task.DirectReply)
            {
                while (DirectReplies.Count >= 6) { SpeechTask drop; DirectReplies.TryDequeue(out drop); }
                DirectReplies.Enqueue(task);
                return;
            }
            if (priority >= 2) { _qHigh.Enqueue(task); return; }
            if (priority == 1) { _qMed.Enqueue(task); return; }
            while (_qNormal.Count >= 3) { SpeechTask drop; _qNormal.TryDequeue(out drop); }
            _qNormal.Enqueue(task);
        }

        private sealed class WelcomeEvent
        {
            public string Name;
            public long Presence;
            public SpeechTask Speech;
            public DateTime At;
        }

        private static readonly ConcurrentQueue<WelcomeEvent> SupporterWelcomes = new ConcurrentQueue<WelcomeEvent>();
        private static readonly ConcurrentQueue<WelcomeEvent> VisitorWelcomes = new ConcurrentQueue<WelcomeEvent>();
        private static readonly ConcurrentDictionary<string, long> ActiveViewers =
            new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> DepartedViewers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static long _presenceSequence;
        private static int _publishingScan;
        private static readonly ConcurrentQueue<SpeechTask> DirectReplies = new ConcurrentQueue<SpeechTask>();
        private static int _giftWaiting;
        private static long _edgeBusyUntil;

        private static void EnqueueWelcome(string name, SpeechTask speech)
        {
            var queue = speech.Excited ? SupporterWelcomes : VisitorWelcomes;
            long presence;
            if (!ActiveViewers.TryGetValue(name, out presence)) return;
            queue.Enqueue(new WelcomeEvent { Name = name, Presence = presence, Speech = speech, At = DateTime.UtcNow });
            // Discard the excess ordinary greetings during a burst, but never delay higher-priority speech.
            WelcomeEvent excess;
            while (queue.Count > 12) queue.TryDequeue(out excess);
        }

        private static void ClearWelcomes()
        {
            WelcomeEvent item;
            while (SupporterWelcomes.TryDequeue(out item)) { }
            while (VisitorWelcomes.TryDequeue(out item)) { }
        }

        private static bool IsCurrentWelcome(WelcomeEvent item)
        {
            long presence;
            return ActiveViewers.TryGetValue(item.Name, out presence) && presence == item.Presence;
        }

        private static bool TryDequeueWelcome(ConcurrentQueue<WelcomeEvent> queue, DateTime now, out SpeechTask task)
        {
            task = null;
            WelcomeEvent first;
            while (queue.TryPeek(out first) && ((now - first.At).TotalSeconds > 12 || !IsCurrentWelcome(first)))
                queue.TryDequeue(out first);
            if (!queue.TryPeek(out first) || (now - first.At).TotalMilliseconds < 420
                || !queue.TryDequeue(out first))
                return false;

            var names = new List<string> { first.Name };
            WelcomeEvent next;
            while (names.Count < 3 && queue.TryPeek(out next) && (next.At - first.At).TotalSeconds <= 1.5
                && queue.TryDequeue(out next))
            {
                if (IsCurrentWelcome(next) && !names.Contains(next.Name)) names.Add(next.Name);
            }
            bool crowd = false;
            while (queue.TryPeek(out next) && (next.At - first.At).TotalSeconds <= 1.5 && queue.TryDequeue(out next))
                crowd |= IsCurrentWelcome(next);
            if (names.Count == 1)
            {
                task = first.Speech;
                return true;
            }

            string audience = string.Join("、", names) + (crowd ? "，还有刚进来的几位" : "");
            task = new SpeechTask
            {
                UseWav = first.Speech.UseWav,
                WavDir = first.Speech.WavDir,
                Excited = first.Speech.Excited,
                SpeakText = first.Speech.Excited
                    ? audience + "都回来啦！来，老朋友们，欢迎回来！"
                    : audience + "，欢迎进来。先坐会儿，看看这一局。"
            };
            return true;
        }

        private static bool TryDequeuePriority(out SpeechTask task)
        {
            task = null;
            if (!_cfg.SpeakEnabled)
            {
                SpeechTask drop;
                while (DirectReplies.TryDequeue(out drop)) { }
                Interlocked.Exchange(ref _pendingRankSpeech, null);
                Interlocked.Exchange(ref _pendingTimerSpeech, null);
                return false;
            }
            if (Volatile.Read(ref _publishingScan) != 0) return false;
            var now = DateTime.UtcNow;

            // The order is fixed. Direct viewer replies take precedence over gift wait and generic welcomes.
            task = Interlocked.Exchange(ref _pendingGiftSpeech, null);
            if (task != null && _cfg.SpeakEnabled && now <= task.ExpiresAtUtc) return true;
            task = null;
            task = Interlocked.Exchange(ref _pendingUrgentTimerSpeech, null);
            if (task != null && _cfg.SpeakEnabled && now <= task.ExpiresAtUtc) return true;
            if (_cfg.SpeakEnabled && DirectReplies.TryDequeue(out task)) return true;
            if (Volatile.Read(ref _giftWaiting) != 0) return false;
            if (_cfg.SpeakEnabled && TryDequeueWelcome(SupporterWelcomes, now, out task)) return true;
            if (_cfg.SpeakEnabled && !SupporterWelcomes.IsEmpty) return false;

            task = Interlocked.Exchange(ref _pendingTimerSpeech, null);
            if (task != null && _cfg.SpeakEnabled && now <= task.ExpiresAtUtc) return true;
            task = Interlocked.Exchange(ref _pendingRankSpeech, null);
            if (task != null && _cfg.SpeakEnabled && now <= task.ExpiresAtUtc) return true;
            if (_qHigh.TryDequeue(out task)) return true;
            if (_qMed.TryDequeue(out task)) return true;
            if (_cfg.SpeakEnabled && TryDequeueWelcome(VisitorWelcomes, now, out task)) return true;
            return _qNormal.TryDequeue(out task);
        }

        private static HttpListener _edgeListener;
        private static Process _edgeProc;
        private static readonly HttpClient _directHttp = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(10) };
        private static readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        private static readonly HttpClient _fishHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        private static DateTime _fishCooldownUntil = DateTime.MinValue;
        private static volatile bool _speechActive = false;


        private static int _joinWelcomeStyle;
        private static int _spectatorWelcomeStyle;


        private static int _supporterWelcomeStyle;
        private static bool _memoryWarningShown;
        private static readonly ViewerMemory _viewerMemory = new ViewerMemory(System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LiveAssistantPro", "viewer-memory.json"));

        private static Dictionary<string, int> _previousChatRows = new Dictionary<string, int>();
        private static readonly List<string> _recentHistory = new List<string>();
        private static readonly Dictionary<string, DateTime> _welcomeCooldown = new Dictionary<string, DateTime>();

        private static SpeechTask _pendingTimerSpeech;
        private static SpeechTask _pendingUrgentTimerSpeech;
        private static int _pendingTimerSeconds = -1;
        private static DateTime _pendingTimerAt = DateTime.MinValue;
        private static int _lastTimerSec = -1;
        private static bool _lastTimerExact;
        private static DateTime _lastTimerSeenAt = DateTime.MinValue;
        private static DateTime _lastAiReplyTime = DateTime.MinValue;
        private static int _llmInFlight = 0;
        private static readonly object _tokenLogLock = new object();

        private static string _currentRankSummary = "";
        private static string _lastTopProvince = "";
        private static readonly Regex ProvinceRegex = new Regex(@"(北京|天津|上海|重庆|河北|山西|辽宁|吉林|黑龙江|江苏|浙江|安徽|福建|江西|山东|河南|湖北|湖南|广东|海南|四川|贵州|云南|陕西|甘肃|青海|台湾|内蒙古|内蒙|广西|西藏|宁夏|新疆|香港|澳门|新乡|洛阳|郑州|开封|南阳|商丘|哈尔滨|尔滨|齐齐哈尔|长春|沈阳|大连|鞍山|济南|青岛|烟台|石家庄|唐山|保定|太原|大同|西安|咸阳|宝鸡|南京|苏州|无锡|常州|杭州|宁波|温州|合肥|芜湖|福州|厦门|泉州|南昌|赣州|武汉|宜昌|长沙|株洲|广州|深圳|佛山|东莞|珠海|南宁|桂林|柳州|海口|三亚|成都|绵阳|贵阳|遵义|昆明|大理|丽江|兰州|银川|西宁|乌鲁木齐|拉萨|呼和浩特|包头|赤峰|鄂尔多斯)");
        private static bool _isRunning = false;

        private static bool _isRecording = false;
        private static string _recordingTargetDir = "";

        private static Window _mainWin;
        private static readonly Dictionary<string, Window> _markers = new Dictionary<string, Window>();
        private static RichTextBox _txtLog;
        private static TextBlock _lblMsg, _lblSuggest, _lblTimer, _lblVipLevel, _lblStats, _lblTokens;
        private static Button _btnFullScreen, _btnBoxChat, _btnToggle, _btnMonitor, _btnBgm, _btnRecWelcome, _btnRecGift;
        private static CheckBox _chkSpeak, _chkFrames, _chkTop, _chkFilter, _chkDuck;
        private static ComboBox _cmbVoice, _cmbLiveDev, _cmbMonDev;
        private static DispatcherTimer _scanTimer;

        private static readonly Regex SuperGifts = new Regex(@"嘉年华|梦幻城堡|浪漫马车|抖音飞艇|无尽浪漫|宇宙之心|一路有你|云中秘境|火山爆发|抖音1号|抖音一号|为爱启航|独角兽|火箭", RegexOptions.Compiled);
        private static readonly Regex MidGifts = new Regex(@"情定三生|摩天大厦|豪华邮轮|兰博基尼|心动丘比特|私人飞机|直升机|传送门|保时捷|爱的发射|为你打call|热气球|真的爱你|做我的猫|爱的守护|男朋友|女朋友", RegexOptions.Compiled);
        private static readonly Regex SmallGifts = new Regex(@"仙女棒|Thuglife|亲吻|棒棒糖|鲜花|小心心|玫瑰|粉丝团灯牌|灯牌|人气票|大啤酒|啤酒|比心|墨镜|礼花|星星|礼物", RegexOptions.Compiled);

        private static System.Threading.Mutex _singleMutex;

        [STAThread]
        public static void Main()
        {
            bool createdNew;
            _singleMutex = new System.Threading.Mutex(true, "LiveAssistantPro_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("Live Assistant Pro 已经在运行中了，请勿重复打开两个窗口（会造成声音重影和重复扣费）！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            NativeWin32.SetProcessDPIAware();
            Directory.CreateDirectory(WelcomeDir);
            Directory.CreateDirectory(GiftDir);
            Directory.CreateDirectory(BgmDir);
            LoadConfig();
            InitEngines();

            var app = new Application();
            app.DispatcherUnhandledException += (s, e) =>
            {
                e.Handled = true;
                try { File.AppendAllText(System.IO.Path.Combine(BaseDir, "error.log"), "[" + DateTime.Now + "] " + e.Exception + "\r\n"); } catch { }
                MessageBox.Show("程序已拦截异常：\n" + e.Exception.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            };

            BuildMainWindow();
            StartSpeechWorker();
            StartBgmWorker();
            StartLocalControlApi();
            app.Run(_mainWin);
        }

        private static void LoadConfig()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var js = new JavaScriptSerializer();
                    _cfg = js.Deserialize<AppConfig>(File.ReadAllText(ConfigPath, Encoding.UTF8)) ?? new AppConfig();
                }
            }
            catch { _cfg = new AppConfig(); }
            if (_cfg.VipTpl == null) _cfg.VipTpl = "热烈欢迎{level}级大哥{name}驾到！";
            if (_cfg.GuestTpl == null) _cfg.GuestTpl = "欢迎{name}大哥来到直播间";
            if (_cfg.FollowTpl == null) _cfg.FollowTpl = "感谢{name}的关注！点点亮灯牌不迷路！";
            if (_cfg.GiftTpl == null) _cfg.GiftTpl = "感谢老板送出的{gift}";
            if (_cfg.KeywordRules == null) _cfg.KeywordRules = "";
            if (string.IsNullOrWhiteSpace(_cfg.LlmApiUrl)) _cfg.LlmApiUrl = "https://api.deepseek.com/v1/chat/completions";
        }

        public static void InitHeadlessForTest()
        {
            LoadConfig();
            if (_rankBoard.Count == 0)
            {
                _rankBoard[1] = new ProvinceStanding { Province = "西藏", Score = 5200000m };
                _rankBoard[2] = new ProvinceStanding { Province = "广东", Score = 4100000m };
                _rankBoard[3] = new ProvinceStanding { Province = "四川", Score = 3800000m };
                _lastTopProvince = "西藏";
                _currentRankSummary = "第1名 西藏，第2名 广东，第3名 四川";
            }
        }

        private static DispatcherTimer _saveDebounce;

        private static readonly object _cfgSaveLock = new object();

        private static void SaveConfig()
        {
            lock (_cfgSaveLock)
            {
                try
                {
                    var js = new JavaScriptSerializer();
                    string tmp = ConfigPath + ".tmp";
                    File.WriteAllText(tmp, js.Serialize(_cfg), Encoding.UTF8);
                    if (File.Exists(ConfigPath)) File.Replace(tmp, ConfigPath, null);
                    else File.Move(tmp, ConfigPath);
                }
                catch { }
            }
        }

        private static void ScheduleSaveConfig()
        {
            if (_mainWin == null) return;
            _mainWin.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_saveDebounce == null)
                {
                    _saveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
                    _saveDebounce.Tick += (s, e) => { _saveDebounce.Stop(); SaveConfig(); };
                }
                _saveDebounce.Stop();
                _saveDebounce.Start();
            }));
        }

        private static void InitEngines()
        {
            var lang = new Language("zh-Hans-CN");
            _ocr = OcrEngine.IsLanguageSupported(lang)
                ? OcrEngine.TryCreateFromLanguage(lang)
                : OcrEngine.TryCreateFromUserProfileLanguages();

            foreach (var v in Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices)
            {
                if (v.Language.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                    _localVoices.Add(v);
            }
            if (_localVoices.Count == 0)
                _localVoices.AddRange(Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices);

            for (int i = 0; i < _localVoices.Count; i++)
                _voiceEntries.Add(new VoiceEntry { Label = "💻 本地 · " + _localVoices[i].DisplayName, Engine = "local", LocalIdx = i });

            var presets = new[]
            {
                new { Name = "晓晓 (甜美女声)", Key = "Xiaoxiao", Azure = "zh-CN-XiaoxiaoNeural" },
                new { Name = "云希 (阳光男声)", Key = "Yunxi", Azure = "zh-CN-YunxiNeural" },
                new { Name = "云健 (激情解说男声)", Key = "Yunjian", Azure = "zh-CN-YunjianNeural" },
                new { Name = "晓伊 (温柔女声)", Key = "Xiaoyi", Azure = "zh-CN-XiaoyiNeural" },
                new { Name = "云扬 (专业播音男声)", Key = "Yunyang", Azure = "zh-CN-YunyangNeural" },
                new { Name = "晓北 (东北话风趣)", Key = "Xiaobei", Azure = "zh-CN-liaoning-XiaobeiNeural" }
            };
            foreach (var p in presets)
                _voiceEntries.Add(new VoiceEntry { Label = "🌐 自然 · " + p.Name, Engine = "edge", VoiceKey = p.Key });
            _voiceEntries.Add(new VoiceEntry { Label = "🎙 声线1：自定义克隆音色 1", Engine = "clone", VoiceKey = "VOICE_CLONE_MODEL_1" });
            _voiceEntries.Add(new VoiceEntry { Label = "🎙 声线2：自定义克隆音色 2 (独立词库)", Engine = "clone", VoiceKey = "VOICE_CLONE_MODEL_2" });

            _audioDevices = NativeWin32.GetOutputDevices();
            if (_audioDevices.Count > 0)
            {
                if (_cfg.MonitorDevId < 0 || _cfg.MonitorDevId >= _audioDevices.Count) _cfg.MonitorDevId = 0;
                if (_cfg.LiveDevId < 0 || _cfg.LiveDevId >= _audioDevices.Count)
                    _cfg.LiveDevId = _audioDevices.Count > 1 ? 1 : 0;
            }
        }

        private static System.Windows.Media.Brush HexBrush(string hex)
        {
            return (System.Windows.Media.Brush)new BrushConverter().ConvertFromString(hex);
        }

        private static Button MakeBtn(string text, string bgHex, string fgHex = "#F5F5F7", double padH = 10, double padV = 7)
        {
            var btn = new Button
            {
                Content = text,
                Background = HexBrush(bgHex),
                Foreground = HexBrush(fgHex),
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                Padding = new Thickness(padH, padV, padH, padV),
                BorderThickness = new Thickness(1),
                BorderBrush = HexBrush("#26FFFFFF")
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            return btn;
        }

        private static void BuildMainWindow()
        {
            _mainWin = new Window
            {
                Title = "Live Assistant Pro · 快速试用",
                Width = 600,
                Height = 820,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = false,
                Background = HexBrush("#141720"),
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Topmost = _cfg.Topmost,
                ResizeMode = ResizeMode.CanMinimize
            };

            var outer = new Border
            {
                CornerRadius = new CornerRadius(0),
                Background = HexBrush("#FF141720"),
                BorderBrush = HexBrush("#38FFFFFF"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0)
            };

            var root = new Grid { Margin = new Thickness(18, 14, 18, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Row 0: 标题栏
            var titleBar = new Grid { Background = System.Windows.Media.Brushes.Transparent };
            titleBar.MouseLeftButtonDown += (s, e) => { if (e.ChangedButton == MouseButton.Left) _mainWin.DragMove(); };

            var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            dots.Children.Add(new Ellipse { Width = 11, Height = 11, Fill = HexBrush("#FF5F56"), Margin = new Thickness(0, 0, 6, 0) });
            dots.Children.Add(new Ellipse { Width = 11, Height = 11, Fill = HexBrush("#FFBD2E"), Margin = new Thickness(0, 0, 6, 0) });
            dots.Children.Add(new Ellipse { Width = 11, Height = 11, Fill = HexBrush("#27C93F") });
            titleBar.Children.Add(dots);

            titleBar.Children.Add(new TextBlock
            {
                Text = "Live Assistant Pro · 正式版",
                Foreground = HexBrush("#A1A1A6"),
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });

            var topRight = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            _chkFrames = new CheckBox { Content = "框线", IsChecked = _cfg.ShowFrames, Foreground = HexBrush("#D1D1D6"), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            _chkTop = new CheckBox { Content = "置顶", IsChecked = _cfg.Topmost, Foreground = HexBrush("#D1D1D6"), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var btnMin = MakeBtn("—", "#2C2C2E", "#F5F5F7", 0, 0); btnMin.Width = 26; btnMin.Height = 24; btnMin.Margin = new Thickness(0, 0, 5, 0);
            var btnClose = MakeBtn("✕", "#FF453A", "#FFFFFF", 0, 0); btnClose.Width = 28; btnClose.Height = 24;
            btnMin.Click += (s, e) => _mainWin.WindowState = WindowState.Minimized;
            btnClose.Click += (s, e) => _mainWin.Close();
            _chkTop.Checked += (s, e) => { _mainWin.Topmost = true; _cfg.Topmost = true; SaveConfig(); };
            _chkTop.Unchecked += (s, e) => { _mainWin.Topmost = false; _cfg.Topmost = false; SaveConfig(); };
            _chkFrames.Checked += (s, e) => { _cfg.ShowFrames = true; RefreshMarkers(); SaveConfig(); };
            _chkFrames.Unchecked += (s, e) => { _cfg.ShowFrames = false; RefreshMarkers(); SaveConfig(); };
            topRight.Children.Add(_chkFrames); topRight.Children.Add(_chkTop); topRight.Children.Add(btnMin); topRight.Children.Add(btnClose);
            titleBar.Children.Add(topRight);
            Grid.SetRow(titleBar, 0);
            root.Children.Add(titleBar);

            // Row 1: 灵动岛提词区
            var island = new Border { CornerRadius = new CornerRadius(16), Background = HexBrush("#FF1C212E"), BorderBrush = HexBrush("#24FFFFFF"), BorderThickness = new Thickness(1), Padding = new Thickness(14, 11, 14, 11), Margin = new Thickness(0, 6, 0, 8) };
            var iStack = new StackPanel();
            var iHead = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            _lblStats = new TextBlock { Text = "进房: 0 · 离房: 0 · 大哥: 0 · 礼物: 0", Foreground = HexBrush("#64D2FF"), FontSize = 11, FontWeight = FontWeights.SemiBold };
            iHead.Children.Add(_lblStats);
            _lblTimer = new TextBlock { Text = "⏱ 等待识别比赛倒计时", Foreground = HexBrush("#FF9F0A"), FontSize = 11, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right };
            iHead.Children.Add(_lblTimer);
            _lblTokens = new TextBlock { Text = "🧠 AI大脑: 已调用 0 次 · 累计 0 Token", Foreground = HexBrush("#30D158"), FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
            _lblMsg = new TextBlock { Text = "已准备就绪，上次框选位置将自动恢复", Foreground = System.Windows.Media.Brushes.White, FontSize = 14.5, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 5) };
            _lblSuggest = new TextBlock { Text = "快捷键：F8 机器人闭嘴 · F9 我听开关 · F10 盯屏开关", Foreground = HexBrush("#FFD60A"), FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            iStack.Children.Add(iHead); iStack.Children.Add(_lblTokens); iStack.Children.Add(_lblMsg); iStack.Children.Add(_lblSuggest);
            island.Child = iStack;
            island.MouseLeftButtonDown += (s, e) => { if (e.ChangedButton == MouseButton.Left) _mainWin.DragMove(); };
            Grid.SetRow(island, 1);
            root.Children.Add(island);

            // Row 2: 单一大框 / 一键全屏识别栏
            var boxCard = new Border { CornerRadius = new CornerRadius(14), Background = HexBrush("#FF181D29"), BorderBrush = HexBrush("#1CFFFFFF"), BorderThickness = new Thickness(1), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 8) };
            var boxGrid = new Grid();
            boxGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            boxGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            boxGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            boxGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            boxGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            boxGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            boxGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _btnFullScreen = MakeBtn("全屏识别", "#0A84FF");
            _btnBoxChat = MakeBtn("框选公屏", "#2C2C2E");
            var btnBoxTimer = MakeBtn("⏱ 框选倒计时", "#2C2C2E");
            btnBoxTimer.ToolTip = "框住比赛计时数字，例如 20:00。";
            btnBoxTimer.Click += (s, e) => PickZone("timer", "#FF9F0A");
            Grid.SetColumn(_btnFullScreen, 0);
            Grid.SetColumn(_btnBoxChat, 2);
            Grid.SetColumn(btnBoxTimer, 4);
            boxGrid.Children.Add(_btnFullScreen);
            boxGrid.Children.Add(_btnBoxChat);
            boxGrid.Children.Add(btnBoxTimer);
            var btnBoxRank = MakeBtn("框选省份榜", "#2C2C2E");
            btnBoxRank.ToolTip = "框住玩法窗口里的排名、队伍名及积分。";
            btnBoxRank.Click += (s, e) => PickZone("rank", "#FFD60A");
            Grid.SetColumn(btnBoxRank, 6);
            boxGrid.Children.Add(btnBoxRank);
            boxGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            boxGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var btnBoxGift = MakeBtn("框选礼物区", "#2C2C2E");
            btnBoxGift.ToolTip = "框住能同时看到送礼人昵称、礼物和数量的区域。";
            btnBoxGift.Click += (s, e) => PickZone("gift", "#BF5AF2");
            Grid.SetColumn(btnBoxGift, 8);
            boxGrid.Children.Add(btnBoxGift);
            boxCard.Child = boxGrid;
            Grid.SetRow(boxCard, 2);
            root.Children.Add(boxCard);

            // Row 3: 主控制栏 (精简为 3 个核心按钮)
            var ctrlGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            _btnToggle = MakeBtn("▶ 开始盯屏识别", "#30D158", "#051B0C");
            var btnStudio = MakeBtn("🎙 录音与话术", "#2C2C2E");
            var btnClear = MakeBtn("🧹 清空", "#2C2C2E");
            Grid.SetColumn(_btnToggle, 0); Grid.SetColumn(btnStudio, 2); Grid.SetColumn(btnClear, 4);
            ctrlGrid.Children.Add(_btnToggle); ctrlGrid.Children.Add(btnStudio); ctrlGrid.Children.Add(btnClear);
            Grid.SetRow(ctrlGrid, 3);
            root.Children.Add(ctrlGrid);

            // Row 4: 规则 + 音色 + 分路声卡
            var setCard = new Border { CornerRadius = new CornerRadius(14), Background = HexBrush("#FF1A1F2B"), BorderBrush = HexBrush("#1CFFFFFF"), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8) };
            var setStack = new StackPanel();

            var line1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            _chkSpeak = new CheckBox { Content = "机器人语音", IsChecked = _cfg.SpeakEnabled, Foreground = HexBrush("#D1D1D6"), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            _chkDuck = new CheckBox { Content = "我说话时让路", IsChecked = _cfg.MicDucking, Foreground = HexBrush("#30D158"), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), ToolTip = "检测到你麦克风在说话时，机器人自动暂停播报避免撞车" };
            _chkFilter = new CheckBox { Content = "抗花哨滤镜", IsChecked = _cfg.HighContrastFilter, Foreground = HexBrush("#64D2FF"), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var btnMinus = MakeBtn("-", "#2C2C2E", "#FFFFFF", 0, 0); btnMinus.Width = 24; btnMinus.Height = 24;
            _lblVipLevel = new TextBlock { Text = _cfg.VipMinLevel.ToString(), Width = 28, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = HexBrush("#FFD60A"), FontSize = 13, FontWeight = FontWeights.Bold };
            var btnPlus = MakeBtn("+", "#2C2C2E", "#FFFFFF", 0, 0); btnPlus.Width = 24; btnPlus.Height = 24;
            line1.Children.Add(_chkSpeak); line1.Children.Add(_chkDuck); line1.Children.Add(_chkFilter);
            line1.Children.Add(new TextBlock { Text = "大哥:", Foreground = HexBrush("#A1A1A6"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
            line1.Children.Add(btnMinus); line1.Children.Add(_lblVipLevel); line1.Children.Add(btnPlus);
            line1.Children.Add(new TextBlock { Text = "级+", Foreground = HexBrush("#FFD60A"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
            setStack.Children.Add(line1);

            var line2 = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            line2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            line2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
            line2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            line2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
            line2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            line2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
            _cmbVoice = new ComboBox { Height = 28, FontSize = 12 };
            foreach (var ve in _voiceEntries) _cmbVoice.Items.Add(ve.Label);
            _cmbVoice.SelectedIndex = Math.Max(0, Math.Min(_cfg.VoiceSelectedIndex, _voiceEntries.Count - 1));
            var btnTest = MakeBtn("🔊 试听", "#2C2C2E", "#FFFFFF", 4, 4);
            _btnMonitor = MakeBtn(_cfg.MonitorOn ? "🎧 我听: 开" : "🔇 我听: 关", _cfg.MonitorOn ? "#30D158" : "#3A3A3C", _cfg.MonitorOn ? "#051B0C" : "#F5F5F7", 4, 4);
            _btnBgm = MakeBtn(_cfg.BgmEnabled ? "🎵 音乐: 开" : "🔇 音乐: 关", _cfg.BgmEnabled ? "#0A84FF" : "#3A3A3C", "#FFFFFF", 4, 4);
            var lblV = new TextBlock { Text = "选择音色:", Foreground = HexBrush("#A1A1A6"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(lblV, 0); Grid.SetColumn(_cmbVoice, 1); Grid.SetColumn(btnTest, 3); Grid.SetColumn(_btnMonitor, 5); Grid.SetColumn(_btnBgm, 7);
            line2.Children.Add(lblV); line2.Children.Add(_cmbVoice); line2.Children.Add(btnTest); line2.Children.Add(_btnMonitor); line2.Children.Add(_btnBgm);
            setStack.Children.Add(line2);

            var line3 = new Grid();
            line3.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            line3.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _cmbLiveDev = new ComboBox { Height = 26, FontSize = 11 };
            _cmbMonDev = new ComboBox { Height = 26, FontSize = 11 };
            for (int i = 0; i < _audioDevices.Count; i++)
            {
                string nm = i + ": " + _audioDevices[i];
                _cmbLiveDev.Items.Add(nm); _cmbMonDev.Items.Add(nm);
            }
            if (_audioDevices.Count > 0)
            {
                _cmbLiveDev.SelectedIndex = _cfg.LiveDevId;
                _cmbMonDev.SelectedIndex = _cfg.MonitorDevId;
            }
            var lLive = new TextBlock { Text = "推给观众:", Foreground = HexBrush("#A1A1A6"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            var lMon = new TextBlock { Text = "我的耳机:", Foreground = HexBrush("#A1A1A6"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            Grid.SetColumn(lLive, 0); Grid.SetColumn(_cmbLiveDev, 1); Grid.SetColumn(lMon, 3); Grid.SetColumn(_cmbMonDev, 4);
            line3.Children.Add(lLive); line3.Children.Add(_cmbLiveDev); line3.Children.Add(lMon); line3.Children.Add(_cmbMonDev);
            setStack.Children.Add(line3);

            setCard.Child = setStack;
            Grid.SetRow(setCard, 4);
            root.Children.Add(setCard);

            // Row 5: 日志区
            var logBorder = new Border { CornerRadius = new CornerRadius(14), Background = HexBrush("#FF0D1017"), BorderBrush = HexBrush("#1CFFFFFF"), BorderThickness = new Thickness(1), Padding = new Thickness(8) };
            _txtLog = new RichTextBox { Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0), IsReadOnly = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"), FontSize = 12, Foreground = HexBrush("#E5E5EA") };
            logBorder.Child = _txtLog;
            Grid.SetRow(logBorder, 5);
            root.Children.Add(logBorder);

            outer.Child = root;
            _mainWin.Content = outer;

            // 事件绑定
            _chkSpeak.Checked += (s, e) => { _cfg.SpeakEnabled = true; SaveConfig(); };
            _chkSpeak.Unchecked += (s, e) => { _cfg.SpeakEnabled = false; SaveConfig(); };
            _chkDuck.Checked += (s, e) => { _cfg.MicDucking = true; SaveConfig(); };
            _chkDuck.Unchecked += (s, e) => { _cfg.MicDucking = false; SaveConfig(); };
            _chkFilter.Checked += (s, e) => { _cfg.HighContrastFilter = true; SaveConfig(); };
            _chkFilter.Unchecked += (s, e) => { _cfg.HighContrastFilter = false; SaveConfig(); };
            btnMinus.Click += (s, e) => { if (_cfg.VipMinLevel > 1) { _cfg.VipMinLevel--; _lblVipLevel.Text = _cfg.VipMinLevel.ToString(); SaveConfig(); } };
            btnPlus.Click += (s, e) => { if (_cfg.VipMinLevel < 99) { _cfg.VipMinLevel++; _lblVipLevel.Text = _cfg.VipMinLevel.ToString(); SaveConfig(); } };

            _cmbVoice.SelectionChanged += (s, e) =>
            {
                if (_cmbVoice.SelectedIndex >= 0)
                {
                    _cfg.VoiceSelectedIndex = _cmbVoice.SelectedIndex;
                    SaveConfig();
                    if (_voiceEntries[_cfg.VoiceSelectedIndex].Engine == "edge") StartEdgeBridge();
                }
            };
            _cmbLiveDev.SelectionChanged += (s, e) => { if (_cmbLiveDev.SelectedIndex >= 0) { _cfg.LiveDevId = _cmbLiveDev.SelectedIndex; SaveConfig(); } };
            _cmbMonDev.SelectionChanged += (s, e) => { if (_cmbMonDev.SelectedIndex >= 0) { _cfg.MonitorDevId = _cmbMonDev.SelectedIndex; SaveConfig(); } };

            _btnMonitor.Click += (s, e) =>
            {
                _cfg.MonitorOn = !_cfg.MonitorOn;
                SaveConfig();
                _btnMonitor.Content = _cfg.MonitorOn ? "🎧 我听: 开" : "🔇 我听: 关";
                _btnMonitor.Background = HexBrush(_cfg.MonitorOn ? "#30D158" : "#3A3A3C");
                _btnMonitor.Foreground = HexBrush(_cfg.MonitorOn ? "#051B0C" : "#F5F5F7");
                AppendLog(_cfg.MonitorOn ? "已开启本机监听（人声+音乐）。" : "已静音本机监听（你这边无声，观众端通过推流声卡照常收听）。", "#64D2FF");
            };

            _btnBgm.Click += (s, e) =>
            {
                _cfg.BgmEnabled = !_cfg.BgmEnabled;
                SaveConfig();
                _btnBgm.Content = _cfg.BgmEnabled ? "🎵 音乐: 开" : "🔇 音乐: 关";
                _btnBgm.Background = HexBrush(_cfg.BgmEnabled ? "#0A84FF" : "#3A3A3C");
                AppendLog(_cfg.BgmEnabled ? "已开启背景音乐循环（有人说话/进房时自动压低闪避）。" : "已关闭背景音乐。", "#64D2FF");
            };

            btnTest.Click += (s, e) => EnqueueSpeech(new SpeechTask { SpeakText = "欢迎新进直播间的老铁，点下方小手柄选你的省份上车！" }, 2);
            btnClear.Click += (s, e) =>
            {
                _txtLog.Document.Blocks.Clear();
                _recentHistory.Clear();
                _previousChatRows.Clear();

                SpeechTask d;
                while (_qHigh.TryDequeue(out d)) { }
                while (_qMed.TryDequeue(out d)) { }
                while (_qNormal.TryDequeue(out d)) { }
                Interlocked.Exchange(ref _pendingTimerSpeech, null);
                ResetGameCommentary();
                _statGuests = 0; _statDepartures = 0; _statVips = 0; _statGifts = 0;
                _lblStats.Text = "进房: 0 · 离房: 0 · 大哥: 0 · 礼物: 0";
            };

            _btnFullScreen.Click += (s, e) =>
            {
                var sb = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                _cfg.ChatRect = RectData.FromRect(sb);

                SaveConfig();
                RefreshMarkers();
                AppendLog(string.Format("已设为全屏一体识别（{0}x{1}），进房/礼物/倒计时全覆盖！", sb.Width, sb.Height), "#30D158");
            };
            _btnBoxChat.Click += (s, e) =>
            {

                PickZone("chat", "#0A84FF");
            };

            btnStudio.Click += (s, e) => OpenVoiceStudioDialog();

            _scanTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
            _scanTimer.Tick += ScanTick;

            _btnToggle.Click += (s, e) =>
            {
                if (_cfg.ChatRect == null || _cfg.ChatRect.ToRect().IsEmpty)
                {
                    var sb = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                    _cfg.ChatRect = RectData.FromRect(sb);
                    SaveConfig();
                    AppendLog(string.Format("未框选区域，已自动启用全屏识别（{0}x{1}）！", sb.Width, sb.Height), "#64D2FF");
                }
                _isRunning = !_isRunning;
                _scanVersion++;
                if (_isRunning)
                {
                    _lastColdTalkAt = DateTime.UtcNow;
                    _scanTimer.Start();
                    _btnToggle.Content = "⏸ 暂停盯屏";
                    _btnToggle.Background = HexBrush("#FF453A");

                    _btnToggle.Foreground = System.Windows.Media.Brushes.White;
                    AppendLog("开始盯屏识别比赛画面与公屏互动。", "#30D158");
                    ScanTick(null, EventArgs.Empty);
                }
                else
                {
                    _scanTimer.Stop();
                    _pendingTimerSeconds = -1;
                    ResetGameCommentary();
                    _btnToggle.Content = "▶ 开始盯屏识别";
                    _btnToggle.Background = HexBrush("#30D158");
                    _btnToggle.Foreground = HexBrush("#051B0C");
                    AppendLog("已暂停盯屏。", "#8E8E93");
                }
            };

            _mainWin.Loaded += (s, e) =>
            {
                RefreshMarkers();
                if (_voiceEntries[_cfg.VoiceSelectedIndex].Engine == "edge") StartEdgeBridge();
                var hwnd = new WindowInteropHelper(_mainWin).Handle;
                var src = HwndSource.FromHwnd(hwnd);
                if (src != null)
                {
                    src.AddHook((IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                    {
                        if (msg == 0x0312) // WM_HOTKEY
                        {
                            int id = wParam.ToInt32();
                            if (id == 9001) { _btnMonitor.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); handled = true; }
                            else if (id == 9002) { _btnToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); handled = true; }
                            else if (id == 9003)
                            {
                                _chkSpeak.IsChecked = !(_chkSpeak.IsChecked == true);
                                AppendLog(_cfg.SpeakEnabled ? "🤖 机器人语音已开启" : "🤫 机器人已闭嘴（你的麦克风不受影响）", "#FFD60A");
                                handled = true;
                            }
                        }
                        return IntPtr.Zero;
                    });
                    NativeWin32.RegisterHotKey(hwnd, 9001, 0, 0x78); // F9
                    NativeWin32.RegisterHotKey(hwnd, 9002, 0, 0x79); // F10
                    NativeWin32.RegisterHotKey(hwnd, 9003, 0, 0x77); // F8
                }
                StartMicMonitor();
                AppendLog("LiveAssistantPro.exe 正式版已启动！(F8 机器人闭嘴 / F9 我听开关 / F10 盯屏开关)", "#30D158");
            };

            _mainWin.Closing += (s, e) =>
            {
                _stopWorker = true;
                SaveConfig();
                try
                {
                    var hwnd = new WindowInteropHelper(_mainWin).Handle;
                    NativeWin32.UnregisterHotKey(hwnd, 9001);
                    NativeWin32.UnregisterHotKey(hwnd, 9002);
                    NativeWin32.UnregisterHotKey(hwnd, 9003);
                } catch { }
                foreach (var mw in _markers.Values.ToList()) { try { mw.Close(); } catch { } }
                try { if (_edgeListener != null) { _edgeListener.Stop(); _edgeListener.Close(); } } catch { }
                try { if (_edgeProc != null && !_edgeProc.HasExited) _edgeProc.Kill(); } catch { }
            };
        }

        private static void OpenVoiceStudioDialog()
        {
            var dlg = new Window
            {
                Title = "🎙 真人录音管理 · 话术与关键词自动答疑",
                Width = 520, Height = 640,
                Background = HexBrush("#141720"),
                Foreground = System.Windows.Media.Brushes.White,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = _mainWin,
                Topmost = true
            };
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var st = new StackPanel { Margin = new Thickness(16) };

            st.Children.Add(new TextBlock { Text = "1. 软件内录制真人语音 (自动存为 WAV)", Foreground = HexBrush("#64D2FF"), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
            var recRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            _btnRecWelcome = MakeBtn("⏺ 录一句「欢迎大哥」", "#0A84FF");
            _btnRecGift = MakeBtn("⏺ 录一句「感谢送礼」", "#BF5AF2");
            _btnRecWelcome.Margin = new Thickness(0, 0, 10, 0);

            var wavListPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            Action refreshWavs = null;
            refreshWavs = () =>
            {
                wavListPanel.Children.Clear();
                foreach (var dirInfo in new[] { new { Tag = "欢迎", Dir = WelcomeDir, Col = "#64D2FF" }, new { Tag = "送礼", Dir = GiftDir, Col = "#BF5AF2" } })
                {
                    if (!Directory.Exists(dirInfo.Dir)) continue;
                    foreach (var f in Directory.GetFiles(dirInfo.Dir, "*.wav"))
                    {
                        string filePath = f;
                        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
                        var lbl = new TextBlock { Text = "[" + dirInfo.Tag + "] " + System.IO.Path.GetFileName(filePath), Foreground = HexBrush(dirInfo.Col), VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 };
                        var bPlay = MakeBtn("▶ 试听", "#2C2C2E", "#FFFFFF", 4, 3);
                        var bDel = MakeBtn("🗑 删除", "#3A1C20", "#FF453A", 4, 3);
                        bPlay.Click += (s, e) => Task.Run(() => RouteWavBytes(File.ReadAllBytes(filePath)));
                        bDel.Click += (s, e) => { try { File.Delete(filePath); refreshWavs(); } catch { } };
                        Grid.SetColumn(lbl, 0); Grid.SetColumn(bPlay, 1); Grid.SetColumn(bDel, 3);
                        row.Children.Add(lbl); row.Children.Add(bPlay); row.Children.Add(bDel);
                        wavListPanel.Children.Add(row);
                    }
                }
                if (wavListPanel.Children.Count == 0)
                    wavListPanel.Children.Add(new TextBlock { Text = "暂无自录 WAV 语音，点击上方按钮即可开始录制。", Foreground = HexBrush("#8E8E93"), FontSize = 11 });
            };

            _btnRecWelcome.Click += (s, e) => { ToggleRecording(WelcomeDir, _btnRecWelcome, "⏺ 录一句「欢迎大哥」"); refreshWavs(); };
            _btnRecGift.Click += (s, e) => { ToggleRecording(GiftDir, _btnRecGift, "⏺ 录一句「感谢送礼」"); refreshWavs(); };
            recRow.Children.Add(_btnRecWelcome); recRow.Children.Add(_btnRecGift);
            st.Children.Add(recRow);
            st.Children.Add(wavListPanel);
            refreshWavs();

            st.Children.Add(new TextBlock { Text = "2. 自定义口播话术（可用 {level} {name} {gift}）", Foreground = HexBrush("#FFD60A"), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
            var tbVip = new TextBox { Text = _cfg.VipTpl, Height = 26, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 6) };
            var tbGuest = new TextBox { Text = _cfg.GuestTpl, Height = 26, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 6) };
            var tbFollow = new TextBox { Text = _cfg.FollowTpl, Height = 26, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 6) };
            var tbGift = new TextBox { Text = _cfg.GiftTpl, Height = 26, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 10) };
            st.Children.Add(new TextBlock { Text = "大哥进房话术:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbVip);
            st.Children.Add(new TextBlock { Text = "路人进房话术:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbGuest);
            st.Children.Add(new TextBlock { Text = "感谢关注话术:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbFollow);
            st.Children.Add(new TextBlock { Text = "收到礼物话术:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbGift);

            st.Children.Add(new TextBlock { Text = "3. 关键词自动答疑（每行一条：关键词1|关键词2=>回复内容）", Foreground = HexBrush("#64D2FF"), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 4) });
            var tbKw = new TextBox { Text = _cfg.KeywordRules, Height = 82, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 10) };
            st.Children.Add(tbKw);

            st.Children.Add(new TextBlock { Text = "4. 🧠 AI 智能接话大脑 (不填 Key 则只做提词，绝不傻读弹幕原文)", Foreground = HexBrush("#30D158"), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 4) });
            var tbLlmUrl = new TextBox { Text = _cfg.LlmApiUrl, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var tbLlmKey = new TextBox { Text = _cfg.LlmApiKey, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var tbLlmModel = new TextBox { Text = _cfg.LlmModel, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var tbLlmPersona = new TextBox { Text = _cfg.LlmPersona, Height = 44, TextWrapping = TextWrapping.Wrap, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 10) };
            st.Children.Add(new TextBlock { Text = "接口地址 (支持 DeepSeek/豆包/OpenAI):", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbLlmUrl);
            st.Children.Add(new TextBlock { Text = "API Key:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbLlmKey);
            st.Children.Add(new TextBlock { Text = "模型名 (如 deepseek-chat):", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbLlmModel);
            st.Children.Add(new TextBlock { Text = "助播人设提示词:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbLlmPersona);
            st.Children.Add(new TextBlock { Text = "5. 🎙 甜美女声克隆 (只需15秒女声样本，无需录字典)", Foreground = HexBrush("#BF5AF2"), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 4) });
            var tbFishKey = new TextBox { Text = _cfg.FishApiKey, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var tbFishId = new TextBox { Text = _cfg.FishModelId, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var tbSovUrl = new TextBox { Text = _cfg.GptSovitsUrl, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var tbSovWav = new TextBox { Text = _cfg.GptSovitsRefWav, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var tbSovTxt = new TextBox { Text = _cfg.GptSovitsRefText, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(new TextBlock { Text = "云端 Fish Audio API Key (零显卡推荐):", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbFishKey);
            st.Children.Add(new TextBlock { Text = "声线1 Fish 音色 Model ID (留空则声线1不可用):", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbFishId);
            st.Children.Add(new TextBlock { Text = "或 声线1 本地 GPT-SoVITS 接口地址:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbSovUrl);
            st.Children.Add(new TextBlock { Text = "声线1 本地参考女声 WAV 路径 (15秒):", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbSovWav);
            st.Children.Add(new TextBlock { Text = "声线1 参考女声说了什么文字:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbSovTxt);
            st.Children.Add(new TextBlock { Text = "6. 🎙 声线2 独立音色（留空则沿用声线1配置）", Foreground = HexBrush("#BF5AF2"), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 4) });
            var tbFishId2 = new TextBox { Text = _cfg.FishModelId2, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var tbSovUrl2 = new TextBox { Text = _cfg.GptSovitsUrl2, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var tbSovWav2 = new TextBox { Text = _cfg.GptSovitsRefWav2, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var tbSovTxt2 = new TextBox { Text = _cfg.GptSovitsRefText2, Height = 24, Background = HexBrush("#252B3B"), Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            st.Children.Add(new TextBlock { Text = "声线2 Fish 音色 Model ID:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbFishId2);
            st.Children.Add(new TextBlock { Text = "声线2 本地 GPT-SoVITS 接口地址:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbSovUrl2);
            st.Children.Add(new TextBlock { Text = "声线2 本地参考 WAV 路径:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbSovWav2);
            st.Children.Add(new TextBlock { Text = "声线2 参考音频文字:", Foreground = HexBrush("#A1A1A6"), FontSize = 11 }); st.Children.Add(tbSovTxt2);
            st.Children.Add(new TextBlock { Text = "说明：动态问答与普通播报都会使用主界面当前选中的音色。", Foreground = HexBrush("#8E8E93"), FontSize = 11, Margin = new Thickness(0, 4, 0, 8) });

            var btnSave = MakeBtn("💾 保存全部配置", "#30D158", "#051B0C");
            btnSave.Click += (s, e) =>
            {
                _cfg.VipTpl = tbVip.Text; _cfg.GuestTpl = tbGuest.Text; _cfg.FollowTpl = tbFollow.Text; _cfg.GiftTpl = tbGift.Text;
                _cfg.KeywordRules = tbKw.Text;
                _cfg.LlmApiUrl = tbLlmUrl.Text.Trim(); _cfg.LlmApiKey = tbLlmKey.Text.Trim(); _cfg.LlmModel = tbLlmModel.Text.Trim(); _cfg.LlmPersona = tbLlmPersona.Text.Trim();
                _cfg.FishApiKey = tbFishKey.Text.Trim(); _cfg.FishModelId = tbFishId.Text.Trim();
                _cfg.GptSovitsUrl = tbSovUrl.Text.Trim(); _cfg.GptSovitsRefWav = tbSovWav.Text.Trim(); _cfg.GptSovitsRefText = tbSovTxt.Text.Trim();
                _cfg.FishModelId2 = tbFishId2.Text.Trim();
                _cfg.GptSovitsUrl2 = tbSovUrl2.Text.Trim(); _cfg.GptSovitsRefWav2 = tbSovWav2.Text.Trim(); _cfg.GptSovitsRefText2 = tbSovTxt2.Text.Trim();
                SaveConfig();
                AppendLog("已保存话术、AI大脑与声音克隆配置！", "#30D158");
                dlg.Close();
            };
            st.Children.Add(btnSave);
            sv.Content = st;
            dlg.Content = sv;
            dlg.ShowDialog();
        }

        private static void ToggleRecording(string targetDir, Button btn, string idleLabel)
        {
            if (!_isRecording)
            {
                _isRecording = true;
                _recordingTargetDir = targetDir;
                NativeWin32.mciSendString("close recsound", null, 0, IntPtr.Zero);
                NativeWin32.mciSendString("open new Type waveaudio Alias recsound", null, 0, IntPtr.Zero);
                NativeWin32.mciSendString("record recsound", null, 0, IntPtr.Zero);
                btn.Content = "⏹ 停止并保存";
                btn.Background = HexBrush("#FF453A");
            }
            else
            {
                _isRecording = false;
                string outWav = System.IO.Path.Combine(_recordingTargetDir, "rec_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".wav");
                NativeWin32.mciSendString("stop recsound", null, 0, IntPtr.Zero);
                NativeWin32.mciSendString("save recsound \"" + outWav + "\"", null, 0, IntPtr.Zero);
                NativeWin32.mciSendString("close recsound", null, 0, IntPtr.Zero);
                btn.Content = idleLabel;
                btn.Background = HexBrush("#0A84FF");
                AppendLog("已保存真人录音: " + System.IO.Path.GetFileName(outWav), "#30D158");
            }
        }

        private static void PickZone(string key, string hexColor)
        {
            _mainWin.Opacity = 0;
            foreach (var mw in _markers.Values) mw.Hide();
            Thread.Sleep(100);

            var ov = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = HexBrush("#44000000"),
                Left = SystemParameters.VirtualScreenLeft, Top = SystemParameters.VirtualScreenTop,
                Width = SystemParameters.VirtualScreenWidth, Height = SystemParameters.VirtualScreenHeight,
                Topmost = true, ShowInTaskbar = false, Cursor = Cursors.Cross
            };
            var cvs = new Canvas { Background = System.Windows.Media.Brushes.Transparent };
            var rectShape = new System.Windows.Shapes.Rectangle { Stroke = HexBrush(hexColor), StrokeThickness = 2.5, Fill = HexBrush("#22FFFFFF"), Visibility = Visibility.Collapsed };
            cvs.Children.Add(rectShape);
            ov.Content = cvs;

            bool down = false;
            System.Windows.Point start = new System.Windows.Point();
            var picked = System.Drawing.Rectangle.Empty;

            ov.MouseLeftButtonDown += (s, e) => { down = true; start = e.GetPosition(cvs); rectShape.Width = 0; rectShape.Height = 0; rectShape.Visibility = Visibility.Visible; ov.CaptureMouse(); };
            ov.MouseMove += (s, e) =>
            {
                if (!down) return;
                var cur = e.GetPosition(cvs);
                Canvas.SetLeft(rectShape, Math.Min(start.X, cur.X));
                Canvas.SetTop(rectShape, Math.Min(start.Y, cur.Y));
                rectShape.Width = Math.Abs(cur.X - start.X);
                rectShape.Height = Math.Abs(cur.Y - start.Y);
            };
            ov.MouseLeftButtonUp += (s, e) =>
            {
                if (!down) return;
                down = false; ov.ReleaseMouseCapture();
                var cur = e.GetPosition(cvs);
                double x = Math.Min(start.X, cur.X), y = Math.Min(start.Y, cur.Y);
                double w = Math.Abs(cur.X - start.X), h = Math.Abs(cur.Y - start.Y);
                if (w > 15 && h > 15)
                {
                    var src = PresentationSource.FromVisual(ov);
                    double sx = src != null ? src.CompositionTarget.TransformToDevice.M11 : 1.0;
                    double sy = src != null ? src.CompositionTarget.TransformToDevice.M22 : 1.0;
                    picked = new System.Drawing.Rectangle((int)Math.Round((ov.Left + x) * sx), (int)Math.Round((ov.Top + y) * sy), (int)Math.Round(w * sx), (int)Math.Round(h * sy));
                }
                ov.Close();
            };
            ov.MouseRightButtonDown += (s, e) => ov.Close();
            ov.KeyDown += (s, e) => { if (e.Key == Key.Escape) ov.Close(); };

            ov.ShowDialog();
            _mainWin.Opacity = 1;
            _mainWin.Activate();

            if (!picked.IsEmpty)
            {
                if (key == "chat") _cfg.ChatRect = RectData.FromRect(picked);
                if (key == "gift") _cfg.GiftRect = RectData.FromRect(picked);
                if (key == "timer")
                {
                    _cfg.TimerRect = RectData.FromRect(picked);
                    _pendingTimerSeconds = -1;
                }
                if (key == "rank")
                {
                    _cfg.RankRect = RectData.FromRect(picked);
                    ResetRankBoard();
                }
                SaveConfig();
                AppendLog(string.Format("已锁定并记住【{0}】: {1}x{2}", key, picked.Width, picked.Height), hexColor);
            }
            RefreshMarkers();
        }

        private static void RefreshMarkers()
        {
            bool show = _cfg.ShowFrames;
            ShowMarker("chat", _cfg.ChatRect != null ? _cfg.ChatRect.ToRect() : System.Drawing.Rectangle.Empty, "#0A84FF", "公屏区", show);
            ShowMarker("gift", _cfg.GiftRect != null ? _cfg.GiftRect.ToRect() : System.Drawing.Rectangle.Empty, "#BF5AF2", "礼物飘屏", show);
            ShowMarker("timer", _cfg.TimerRect != null ? _cfg.TimerRect.ToRect() : System.Drawing.Rectangle.Empty, "#FF9F0A", "倒计时", show);
            ShowMarker("rank", _cfg.RankRect != null ? _cfg.RankRect.ToRect() : System.Drawing.Rectangle.Empty, "#FFD60A", "省份榜", show);
        }

        private static void ShowMarker(string key, System.Drawing.Rectangle rect, string hex, string label, bool visible)
        {
            if (_markers.ContainsKey(key)) { try { _markers[key].Close(); } catch { } _markers.Remove(key); }
            if (!visible || rect.IsEmpty) return;

            var src = PresentationSource.FromVisual(_mainWin);
            double sx = src != null ? src.CompositionTarget.TransformToDevice.M11 : 1.0;
            double sy = src != null ? src.CompositionTarget.TransformToDevice.M22 : 1.0;

            var mw = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = null,
                Topmost = true, ShowInTaskbar = false,
                Left = rect.X / sx, Top = rect.Y / sy,
                Width = Math.Max(60, rect.Width / sx), Height = Math.Max(36, rect.Height / sy),
                MinWidth = 60, MinHeight = 36
            };

            var brush = HexBrush(hex);
            var grid = new Grid { Background = null };
            grid.Children.Add(new Border { BorderBrush = brush, BorderThickness = new Thickness(2.5), CornerRadius = new CornerRadius(6), Background = null });

            var tag = new Border { Background = brush, CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2, 6, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(3, 3, 0, 0), Cursor = Cursors.SizeAll };
            tag.Child = new TextBlock { Text = "✥ " + label, Foreground = System.Windows.Media.Brushes.Black, FontSize = 10, FontWeight = FontWeights.Bold };
            tag.MouseLeftButtonDown += (s, e) => mw.DragMove();
            grid.Children.Add(tag);

            var close = new Border { Background = HexBrush("#FF453A"), CornerRadius = new CornerRadius(8), Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 3, 0), Cursor = Cursors.Hand };
            close.Child = new TextBlock { Text = "✕", Foreground = System.Windows.Media.Brushes.White, FontSize = 10, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            close.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                if (key == "chat") _cfg.ChatRect = null;
                if (key == "gift") _cfg.GiftRect = null;
                if (key == "timer") { _cfg.TimerRect = null; _lblTimer.Text = "⏱ 等待识别比赛倒计时"; }
                if (key == "rank") { _cfg.RankRect = null; ResetRankBoard(); }
                SaveConfig();
                _markers.Remove(key);
                mw.Close();
            };
            grid.Children.Add(close);

            var thumb = new Thumb { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 1, 1), Cursor = Cursors.SizeNWSE, Background = brush, Opacity = 0.85 };
            thumb.DragDelta += (s, e) =>
            {
                mw.Width = Math.Max(mw.MinWidth, mw.Width + e.HorizontalChange);
                mw.Height = Math.Max(mw.MinHeight, mw.Height + e.VerticalChange);
            };
            grid.Children.Add(thumb);

            Action sync = () =>
            {
                var r = new System.Drawing.Rectangle((int)Math.Round(mw.Left * sx), (int)Math.Round(mw.Top * sy), (int)Math.Round(mw.ActualWidth * sx), (int)Math.Round(mw.ActualHeight * sy));
                if (r.Width < 20 || r.Height < 20) return;
                if (key == "chat") _cfg.ChatRect = RectData.FromRect(r);
                if (key == "gift") _cfg.GiftRect = RectData.FromRect(r);
                if (key == "timer") _cfg.TimerRect = RectData.FromRect(r);
                if (key == "rank") _cfg.RankRect = RectData.FromRect(r);
                ScheduleSaveConfig();
            };
            mw.LocationChanged += (s, e) => sync();
            mw.SizeChanged += (s, e) => sync();
            mw.Content = grid;
            mw.Show();
            _markers[key] = mw;
        }

        private static Bitmap CaptureScreenRegion(System.Drawing.Rectangle rect)
        {
            if (rect.IsEmpty || rect.Width < 10 || rect.Height < 10) return null;
            var bitmap = new Bitmap(rect.Width, rect.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            try
            {
                using (var g = Graphics.FromImage(bitmap)) g.CopyFromScreen(rect.Location, System.Drawing.Point.Empty, rect.Size);
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        private sealed class ScreenOcrCache
        {
            private const int MaximumPixelBytes = 16 * 1024 * 1024;
            private readonly Func<Bitmap, List<string>> _recognize;
            private byte[] _previous;
            private byte[] _working;
            private int _width, _height;
            private bool _contrast;
            private List<string> _lines;

            public ScreenOcrCache(Func<Bitmap, List<string>> recognize)
            {
                _recognize = recognize;
            }

            public List<string> Read(Bitmap bitmap)
            {
                if (bitmap == null) return null;

                bool contrast = _cfg.HighContrastFilter;
                int rowSize = bitmap.Width * 3;
                long frameSize = (long)rowSize * bitmap.Height;
                if (frameSize > MaximumPixelBytes) return _recognize(bitmap);

                int size = (int)frameSize;
                if (_working == null || _working.Length != size) _working = new byte[size];
                var rect = new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height);
                var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                try
                {
                    CopyPixelRows(data, _working, rowSize);
                }
                finally { bitmap.UnlockBits(data); }

                if (_lines != null && _width == bitmap.Width && _height == bitmap.Height && _contrast == contrast
                    && SamePixels(_working, _previous))
                    return _lines;

                var lines = _recognize(bitmap);
                var old = _previous;
                _previous = _working;
                _working = old;
                _width = bitmap.Width;
                _height = bitmap.Height;
                _contrast = contrast;
                _lines = lines;
                return lines;
            }

            private static bool SamePixels(byte[] left, byte[] right)
            {
                if (right == null || left.Length != right.Length) return false;
                for (int i = 0; i < left.Length; i++)
                {
                    if (left[i] != right[i]) return false;
                }
                return true;
            }
        }

        private static readonly ScreenOcrCache TimerFrames = new ScreenOcrCache(RecognizeScreenBitmap);
        private static readonly ScreenOcrCache ChatFrames = new ScreenOcrCache(RecognizeScreenBitmap);
        private static readonly ScreenOcrCache GiftFrames = new ScreenOcrCache(ReadGiftCapturedRegion);
        private static readonly ScreenOcrCache RankFrames = new ScreenOcrCache(RecognizeScreenBitmap);

        private static void CopyPixelRows(BitmapData data, byte[] destination, int rowSize)
        {
            if (data.Stride == rowSize)
            {
                Marshal.Copy(data.Scan0, destination, 0, rowSize * data.Height);
                return;
            }
            for (int row = 0; row < data.Height; row++)
                Marshal.Copy(IntPtr.Add(data.Scan0, row * data.Stride), destination, row * rowSize, rowSize);
        }

        private static List<string> ReadGiftCapturedRegion(Bitmap bitmap)
        {
            if (bitmap == null) return null;
            var primary = RecognizeScreenBitmap(bitmap);
            var now = DateTime.UtcNow;
            var parsed = primary.Select(line => ReadGiftEvent(line, true, now)).ToList();
            bool needsAlternate = primary.Select((line, index) => new { line, index })
                .Any(row => (GiftNotice.IsMatch(row.line) || GiftCombo.IsMatch(row.line))
                    && (parsed[row.index] == null || !IsKnownGiftName(parsed[row.index].Gift)));
            if (!needsAlternate) return primary;

            var inverted = new ColorMatrix(new[]
            {
                new[] { -1f, 0f, 0f, 0f, 0f },
                new[] { 0f, -1f, 0f, 0f, 0f },
                new[] { 0f, 0f, -1f, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 1f, 1f, 1f, 0f, 1f }
            });
            using (var alternate = new Bitmap(bitmap.Width, bitmap.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            using (var attributes = new ImageAttributes())
            {
                attributes.SetColorMatrix(inverted);
                using (var g = Graphics.FromImage(alternate))
                    g.DrawImage(bitmap, new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height),
                        0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, attributes);
                foreach (string line in RecognizeScreenBitmap(alternate))
                {
                    var result = ReadGiftEvent(line, true, now);
                    if (result == null || !IsKnownGiftName(result.Gift) || result.Gift.Length < 4) continue;
                    for (int index = 0; index < primary.Count; index++)
                    {
                        var old = parsed[index];
                        var notice = GiftNotice.Match(primary[index]);
                        if (old == null)
                        {
                            if (!notice.Success || CleanViewerName(notice.Groups["viewer"].Value, "") != result.Viewer) continue;
                        }
                        else if (IsKnownGiftName(old.Gift) || old.Viewer != result.Viewer || old.Count != result.Count
                            || GiftNameDistance(old.Gift, result.Gift) > (result.Gift.Length >= 5 ? 2 : 1))
                        {
                            continue;
                        }
                        primary[index] = line;
                        parsed[index] = result;
                        break;
                    }
                }
            }
            return primary;
        }

        private static int GiftNameDistance(string first, string second)
        {
            var row = Enumerable.Range(0, second.Length + 1).ToArray();
            for (int i = 1; i <= first.Length; i++)
            {
                int diagonal = row[0];
                row[0] = i;
                for (int j = 1; j <= second.Length; j++)
                {
                    int before = row[j];
                    row[j] = Math.Min(Math.Min(before + 1, row[j - 1] + 1),
                        diagonal + (first[i - 1] == second[j - 1] ? 0 : 1));
                    diagonal = before;
                }
            }
            return row[second.Length];
        }

        // The scan gate holds one frame at a time. Reuse buffers for the configured crop sizes.
        private static readonly Dictionary<int, byte[]> ScanPixelBuffers = new Dictionary<int, byte[]>();

        private static List<string> RecognizeScreenBitmap(Bitmap raw)
        {
            var lines = new List<string>();
            if (_ocr == null) return lines;

            double maxSide = Math.Max(raw.Width, raw.Height);
            double scale = maxSide <= 350 ? 3.0 : (maxSide <= 650 ? 2.5 : (maxSide <= 1000 ? 2.0 : Math.Min(1.5, 2400.0 / maxSide)));
            int pad = maxSide <= 350 ? 12 : 0;
            int drawW = Math.Max(1, (int)(raw.Width * scale));
            int drawH = Math.Max(1, (int)(raw.Height * scale));
            int width = drawW + pad * 2;
            int height = drawH + pad * 2;
            int rowSize = width * 4;
            int length = rowSize * height;
            byte[] pixels;
            lock (ScanPixelBuffers)
            {
                if (!ScanPixelBuffers.TryGetValue(length, out pixels))
                {
                    if (ScanPixelBuffers.Count >= 6) ScanPixelBuffers.Clear();
                    pixels = new byte[length];
                    ScanPixelBuffers.Add(length, pixels);
                }
            }

            var rect = new System.Drawing.Rectangle(0, 0, width, height);
            using (var resized = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var graphics = Graphics.FromImage(resized))
                {
                    if (pad > 0) graphics.Clear(System.Drawing.Color.Black);
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(raw, new System.Drawing.Rectangle(pad, pad, drawW, drawH));
                }

                var data = resized.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try { CopyPixelRows(data, pixels, rowSize); }
                finally { resized.UnlockBits(data); }

                if (_cfg.HighContrastFilter)
                {
                    // 平滑对比度拉伸（75..195 -> 0..255），保留中文抗锯齿笔画不断裂
                    for (int i = 0; i < length; i += 4)
                    {
                        byte max = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
                        int v = (max - 75) * 255 / 120;
                        byte color = (byte)(v < 0 ? 0 : (v > 255 ? 255 : v));
                        pixels[i] = pixels[i + 1] = pixels[i + 2] = color;
                    }
                }

                using (var writer = new DataWriter())
                {
                    writer.WriteBytes(pixels);
                    using (var image = SoftwareBitmap.CreateCopyFromBuffer(
                        writer.DetachBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore))
                    {
                        var recognized = AwaitOp(_ocr.RecognizeAsync(image));
                        foreach (var line in recognized.Lines)
                        {
                            string text = Regex.Replace(line.Text, @"\s+", " ").Trim();
                            text = Regex.Replace(text, @"(?<=[\u4e00-\u9fff])\s+(?=[\u4e00-\u9fff])", "");
                            if (text.Length > 0) lines.Add(text);
                        }
                    }
                }
            }
            return lines;
        }

        private static bool IsGreetingChat(string norm)
        {
            if (string.IsNullOrEmpty(norm)) return false;
            return Regex.IsMatch(norm, @"^(?:主播|小姐姐|美女|请问)?(?:你好|您好|哈喽|hello|hi|在吗|主播好|晚上好|下午好|早上好)[呀啊嘛吗呢]?(?:主播|小姐姐|美女)?$", RegexOptions.IgnoreCase);
        }

        private static bool IsExplicitViewerInteraction(string line)
        {
            if (GameJoin.IsMatch(line)) return true;
            int separator = line.IndexOfAny(new[] { ':', '：' });
            string body = separator >= 0 ? line.Substring(separator + 1).Trim() : line;
            string norm = StripPunctuation(body);
            if (norm.Length == 0) return false;
            return Regex.IsMatch(body, @"[?？]$")
                || IsGreetingChat(norm)
                || MatchProvinceGameReply(body) != null
                || MatchSmartChatReply(body) != null
                || Regex.IsMatch(norm, @"(?:吗|嘛|么|呢|没)$|怎么|咋|多少|啥|什么|哪|几岁|多大|排第几|第几名|为什么|为啥|什么用|有什么用", RegexOptions.IgnoreCase);
        }
        private static int _scanBusy = 0;
        private static int _scanVersion;

        private static readonly string[] MinuteNames =
        {
            "", "一", "二", "三", "四", "五", "六", "七", "八", "九", "十",
            "十一", "十二", "十三", "十四", "十五", "十六", "十七", "十八", "十九", "二十"
        };

        private static readonly Regex TimerLabel = new Regex(
            @"^(?:PK)?(?:倒计时|还剩|剩余(?:时间)?|距离(?:比赛|本局|PK)?结束|PK):?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex TimerClock = new Regex(@"^([0-9]{1,2}):([0-5][0-9])$", RegexOptions.Compiled);
        private static readonly Regex TimerMinutes = new Regex(
            @"^(?:最后)?([0-9]{1,2}|[一二两三四五六七八九十]{1,2})(?:分钟|分)(?:([0-5]?[0-9])秒)?$",
            RegexOptions.Compiled);

        private static int GetRemainingMinute(int seconds)
        {
            return (seconds + 59) / 60;
        }

        private static readonly Regex TimerSecondsExplicit = new Regex(@"^([0-5]?[0-9])秒$", RegexOptions.Compiled);
        private static readonly Regex TimerSecondsBare = new Regex(@"^([0-5]?[0-9])$", RegexOptions.Compiled);

        private static bool TryParseTimerValue(string text, bool dedicatedBox, out int seconds, out bool exact)
        {
            seconds = 0;
            exact = false;
            var clock = TimerClock.Match(text);
            var minutes = TimerMinutes.Match(text);
            if (!clock.Success && !minutes.Success)
            {
                if (dedicatedBox)
                {
                    var secExp = TimerSecondsExplicit.Match(text);
                    if (secExp.Success)
                    {
                        seconds = int.Parse(secExp.Groups[1].Value);
                        exact = true;
                        return seconds >= 0 && seconds <= 59;
                    }
                    // 裸数字（无“秒”字，如 "10"）仅在已进入最后75秒倒计时时才按秒解析，防止把“10分钟”误判成“10秒”！
                    var secBare = TimerSecondsBare.Match(text);
                    if (secBare.Success && _lastTimerSec >= 0 && _lastTimerSec <= 75)
                    {
                        seconds = int.Parse(secBare.Groups[1].Value);
                        exact = true;
                        return seconds >= 0 && seconds <= 59;
                    }
                }
                return false;
            }

            var match = clock.Success ? clock : minutes;
            string number = match.Groups[1].Value;
            int minute;
            if (!int.TryParse(number, out minute))
                minute = Array.IndexOf(MinuteNames, number == "两" ? "二" : number);
            exact = match.Groups[2].Success;
            seconds = minute * 60 + (exact ? int.Parse(match.Groups[2].Value) : 0);
            return minute >= 0 && seconds <= 20 * 60 && (exact || minute >= 1);
        }

        private static bool TryReadMatchTimer(List<string> lines, bool dedicatedBox, out int seconds, out bool exact)
        {
            seconds = 0;
            exact = false;
            if (lines == null) return false;
            bool afterLabel = false;
            foreach (string raw in lines)
            {
                string line = NormalizeTimerLine(raw);
                var label = TimerLabel.Match(line);
                string value = label.Success ? line.Substring(label.Length) : line;
                if ((dedicatedBox || label.Success || afterLabel) && TryParseTimerValue(value, dedicatedBox, out seconds, out exact))
                    return true;
                afterLabel = label.Success && value.Length == 0;
            }
            return false;
        }

        private static string NormalizeTimerLine(string raw)
        {
            return Regex.Replace(raw.Normalize(NormalizationForm.FormKC), @"\s+", "").TrimEnd('。', '！', '!');
        }

        private static bool IsTimerOcrLine(string raw)
        {
            string line = NormalizeTimerLine(raw);
            var label = TimerLabel.Match(line);
            string value = label.Success ? line.Substring(label.Length) : line;
            int seconds;
            bool exact;
            return (label.Success && value.Length == 0) || TryParseTimerValue(value, false, out seconds, out exact);
        }

        private static string GetMinuteAnnouncement(int minute, int seconds)
        {
            switch (minute)
            {
                case 20:
                    return seconds >= 1190 ? "二十分钟比赛开始了，大哥们，给家乡加把劲！" : "大哥们，本局还剩二十分钟左右！";
                case 15: return "大哥们，还剩十五分钟，继续给家乡助力！";
                case 10: return "比赛过半，还剩十分钟，大哥们稳住节奏！";
                case 5: return "还剩最后五分钟，大哥们，一起把排名往前冲！";
                case 3: return "最后三分钟，大哥们，准备发力！";
                case 2: return "还剩两分钟，大哥们，抓紧给家乡加把劲！";
                case 1: return "还剩最后一分钟，咱们看看这局最后怎么收尾。";
                default:
                    switch (minute % 3)
                    {
                        case 0: return "看一下时间，还剩" + MinuteNames[minute] + "分钟。";
                        case 1: return "这一局还有" + MinuteNames[minute] + "分钟。";
                        default: return "计时走到最后" + MinuteNames[minute] + "分钟了。";
                    }
            }
        }

        private static int _roundCounter = 0;
        private static bool _announcedRoundStart = false;
        private static bool _announced15Min = false;
        private static bool _announced10Min = false;
        private static bool _announced5Min = false;
        private static bool _announcedLastMinute = false;
        private static bool _announcedLast30 = false;
        private static bool _announcedLast10 = false;
        private static int _lastSecCountdownSpoken = -1;
        private static DateTime _lastUserInteractionAt = DateTime.MinValue;
        private static string _lastDirectAnswerText = "";
        private static DateTime _lastDirectAnswerAt = DateTime.MinValue;

        public static string TestTimerNode(int seconds)
        {
            return ProcessTimerSecondsInternal(seconds, true, DateTime.UtcNow);
        }

        public static string TestTimerOcr(string ocrLine, bool dedicatedBox)
        {
            int sec;
            bool exact;
            if (!TryReadMatchTimer(new List<string> { ocrLine }, dedicatedBox, out sec, out exact))
                return "UNPARSED";
            return ProcessTimerSecondsInternal(sec, exact, DateTime.UtcNow);
        }

        private static string PickRand(params string[] choices)
        {
            return choices[_rng.Next(choices.Length)];
        }

        private static string ProcessTimerSecondsInternal(int seconds, bool exact, DateTime now)
        {
            // 严防从 1.5 分钟以上（如 10 分钟）瞬间误跳成 <=30 秒
            if (_lastTimerSec > 90 && seconds <= 30) return null;
            int minute = GetRemainingMinute(seconds);
            int previousMinute = _lastTimerSec < 0 ? -1 : GetRemainingMinute(_lastTimerSec);
            bool newRound = (previousMinute < 0 && minute == 20 && seconds >= 1185)
                || (previousMinute >= 0 && previousMinute < 20 && minute == 20 && seconds >= 1185);
            if (newRound)
            {
                _roundCounter++;
                _announcedRoundStart = false;
                _announced15Min = false;
                _announced10Min = false;
                _announced5Min = false;
                _announcedLastMinute = false;
                _announcedLast30 = false;
                _announcedLast10 = false;
                _lastSecCountdownSpoken = -1;
            }
            _lastTimerSec = seconds;
            _lastTimerExact = exact;
            _lastTimerSeenAt = now;

            if (seconds <= 5 && seconds >= 1 && _lastSecCountdownSpoken != seconds)
            {
                _lastSecCountdownSpoken = seconds;
                return string.Format("倒计时{0}秒！", seconds);
            }
            if (seconds <= 10 && seconds > 5 && !_announcedLast10)
            {
                _announcedLast10 = true;
                return "最后十秒钟决胜时刻，有票的兄弟赶紧上，别留遗憾！";
            }
            if (seconds <= 30 && seconds > 10 && !_announcedLast30)
            {
                _announcedLast30 = true;
                return PickRand(
                    "最后三十秒倒计时了，盯住榜单，咱们稳住这一波！",
                    "还有最后三十秒！偷家的红绿仙女棒准备，千万别松懈！",
                    "最后三十秒冲刺啦！兄弟们把手速拉满，守住排名！"
                );
            }
            if (minute == 1 && seconds <= 60 && seconds > 30 && !_announcedLastMinute)
            {
                _announcedLastMinute = true;
                return PickRand(
                    "还剩最后一分钟了！兄弟们最后六十秒抓紧冲刺，红绿仙女棒准备！",
                    "倒计时最后一分钟！有免费赞和红棒的哥哥抓紧上车冲榜！",
                    "最后六十秒决战马上开始，各省老乡准备发力！"
                );
            }
            if (minute == 15 && !_announced15Min)
            {
                _announced15Min = true;
                // 半小时两局中隔局播报15分钟提示，避免每局都机械重复
                if (_roundCounter % 2 == 1)
                    return PickRand(
                        "大哥们，还剩十五分钟，继续给家乡助力！",
                        "本局还剩十五分钟，兄弟们稳住节奏别掉队！"
                    );
                return null;
            }
            if (minute == 10 && !_announced10Min)
            {
                _announced10Min = true;
                return PickRand(
                    "现在就最后的十分钟了！大哥们把点赞和红仙女棒节奏拉起来！",
                    "比赛过半还剩最后十分钟，落后的省份抓紧追分啦！"
                );
            }
            if (minute == 5 && !_announced5Min)
            {
                _announced5Min = true;
                return PickRand(
                    "还剩最后五分钟啦，兄弟们稳住排名往前冲！",
                    "最后五分钟冲刺时刻，大哥们一起把排名往前顶！"
                );
            }
            if (minute == 20 && seconds >= 1185 && !_announcedRoundStart)
            {
                _announcedRoundStart = true;
                return PickRand(
                    "二十分钟比赛正式开始了！大哥们点下方小手柄选家乡，咱们一起冲榜！",
                    "新的一局二十分钟开打啦！快点小手柄加入你的省份战队！",
                    "二十分钟争霸赛开局！兄弟们免费赞点起来，看看谁先领跑！"
                );
            }
            if (minute != previousMinute && minute > 0 && minute < 20)
                return GetMinuteAnnouncement(minute, seconds);
            return null;
        }

        private static void ProcessTimerLines(List<string> lines, bool dedicatedBox)
        {
            int seconds;
            bool exact;
            if (!TryReadMatchTimer(lines, dedicatedBox, out seconds, out exact))
            {
                _pendingTimerSeconds = -1;
                return;
            }

            int minute = GetRemainingMinute(seconds);
            int previousMinute = _lastTimerSec < 0 ? -1 : GetRemainingMinute(_lastTimerSec);
            var now = DateTime.UtcNow;
            double elapsed = (now - _lastTimerSeenAt).TotalSeconds;
            bool newRound = previousMinute >= 0 && ((previousMinute < 20 && minute == 20 && seconds >= 1185) || (previousMinute <= 2 && minute >= 14 && minute <= 20))
                && (previousMinute <= 2 || elapsed >= 15);

            if (previousMinute >= 0 && !newRound)
            {
                bool jumped = exact && _lastTimerExact
                    ? _lastTimerSec - seconds > elapsed + 8
                    : (previousMinute - minute - 1) * 60 > elapsed + 8;
                if (minute > previousMinute || (exact && _lastTimerExact && seconds > _lastTimerSec) || jumped)
                {
                    _pendingTimerSeconds = -1;
                    return;
                }
            }

            // 防止单帧 OCR 漏掉左边数字 "1"（把 15:00 误扫成 5:00）：分钟变化需连续 2 帧一致才确认触发
            if (minute != previousMinute)
            {
                bool confirmed = _pendingTimerSeconds >= 0 && GetRemainingMinute(_pendingTimerSeconds) == minute
                    && (now - _pendingTimerAt).TotalSeconds <= 5;
                _pendingTimerSeconds = seconds;
                _pendingTimerAt = now;
                if (!confirmed) return;
            }

            _pendingTimerSeconds = -1;
            string timerMsg = ProcessTimerSecondsInternal(seconds, exact, now);

            if (_lblTimer != null) _lblTimer.Dispatcher.BeginInvoke(new Action(() =>
            {
                _lblTimer.Text = minute == 0 ? "⏱ 本局已结束" : string.Format("⏱ 本局进度 · 剩余 {0} 分钟", minute);
            }));

            if (minute == 0)
            {
                _announcedRoundStart = false;
                _announced15Min = false;
                _announced10Min = false;
                _announced5Min = false;
                _announcedLastMinute = false;
                _announcedLast30 = false;
                _announcedLast10 = false;
                _lastSecCountdownSpoken = -1;
                ResetGameCommentary();
                return;
            }
            if (newRound && previousMinute > 0) ResetGameCommentary();

            if (!string.IsNullOrEmpty(timerMsg))
            {
                AppendLog("[⏱ 倒计时] " + timerMsg, "#FF9F0A");
                _lblSuggest.Dispatcher.BeginInvoke(new Action(() => _lblSuggest.Text = timerMsg));
                if (_cfg.SpeakEnabled)
                {
                    bool urgent = seconds <= 30 || seconds >= 1185 || minute == 1;
                    if (urgent)
                        Interlocked.Exchange(ref _pendingUrgentTimerSpeech, new SpeechTask { SpeakText = timerMsg, Excited = seconds <= 30, ExpiresAtUtc = now.AddSeconds(20) });
                    else
                        Interlocked.Exchange(ref _pendingTimerSpeech, new SpeechTask { SpeakText = timerMsg, ExpiresAtUtc = now.AddSeconds(20) });
                }
            }
        }

        public static string NormalizeOcrText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string s = Regex.Replace(text, @"(?<=[\u4e00-\u9fff])\s+(?=[\u4e00-\u9fff])", "");
            s = s.Replace("亻山", "仙").Replace("神泌", "神秘").Replace("冫中", "冲")
                           .Replace("讠隹", "谁").Replace("女捧", "女棒").Replace("红捧", "红棒").Replace("绿捧", "绿棒").Replace("扌台", "抬")
                           .Replace("上氵每", "上海").Replace("另刂", "别").Replace("A 丨", "AI")
                           .Replace("占关注", "点关注").Replace("前十各", "前十名").Replace("仝投", "空投")
                           .Replace("謡个脸", "露个脸").Replace("在哪丿", "在哪儿").Replace("涌入", "加入")
                           .Replace("扌番", "播").Replace("主届", "主播").Replace("主惱", "主播")
                           .Replace("棒棒瑭", "棒棒糖").Replace("内象古", "内蒙古");
            return s;
        }

        private static bool IsSelfUiLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return true;
            if (line.Contains("本局进度") || line.Contains("本局已结束")) return true;
            if (Regex.IsMatch(line, @"[\{\}]|直推成功|已调用\s*\d+\s*次|累计\s*\d+\s*Token|存命中")) return true;
            if (Regex.IsMatch(line, @"\[(?:[^\]]{0,12})?(?:观众|礼物|加入|智能|热情|配合|暖场|北京|记忆|赛况|语音|声线|公屏|DeepSeek|识别异常|感谢点赞|弹幕提词)")) return true;
            if (Regex.IsMatch(line, @"^(?:卩|1|l)?\s*[0-9]{1,2}\s*[:：]\s*[0-9]{2}\s*[:：]\s*[0-9]{2}\s*\]")) return true;
            if (Regex.IsMatch(line, @"^问\s*[:：]\s*(?:你吃了吗|几岁|吃什么|你好吗主播)[？?]?$")) return true;
            string norm = StripPunctuation(line);
            if (Regex.IsMatch(norm, @"^(?:充值|礼物|更多|分享|关注|粉丝团|说点什么|发送|关闭|打开|展开|收起|赞|点赞)$")) return true;
            return Regex.IsMatch(line, @"Live Assistant|AI大脑|推给观众|我的耳机|选择音色|声线1|声线2|开始盯屏|暂停盯屏|一键全屏|框选单个|框选公屏|框选礼物区|倒计时:|进房:|提词：|录音与话术|抗花哨滤镜|我说话时让路|机器人语音|红仙女棒加一万票|绿仙女棒给对手|实时陪大家|点下方小手柄|礼物回应|赛况解说|自动答疑|智能答疑|本机监听|背景音乐");
        }

        private static string CleanViewerName(string raw, string fallback = "老铁")
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            string s = Regex.Replace(raw.Normalize(NormalizationForm.FormKC), @"^\s*(?:房管\s+|管理\s+)?(?:(?:VIP|Lv\.?|V|等级)\s*\d{1,3}\s*级?|\d{1,3}\s*级)?\s*", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"(?<=\d)\s+(?=\d)", "");
            s = Regex.Replace(s, @"^[\s\p{P}\p{S}]+|[\s\p{P}\p{S}]+$", "").Trim();
            return string.IsNullOrEmpty(s) ? fallback : s;
        }

        private sealed class ProvinceStanding
        {
            public string Province;
            public decimal? Score;
        }

        private static readonly Regex RankCell = new Regex(
            @"(?:^|\s+)(?:第\s*|#\s*)?([1-9][0-9]?)\s*(?:名|[.、):])?\s*" + ProvinceRegex + @"(?:省|市)?",
            RegexOptions.Compiled);
        private static readonly Regex RankScore = new Regex(
            @"^(?:(?:积分|票数|得分|分数)\s*:?\s*)?([0-9][0-9,]*(?:\.[0-9]+)?)\s*(万|亿)?\s*(?:积分|分|票)?$",
            RegexOptions.Compiled);
        private static SortedDictionary<int, ProvinceStanding> _rankBoard = new SortedDictionary<int, ProvinceStanding>();
        private static SortedDictionary<int, ProvinceStanding> _rankCandidate;
        private static DateTime _rankCandidateAt;
        private static DateTime _rankBoardAt;
        private static DateTime _lastPlayAt;
        private static DateTime _lastRankCommentAt;
        private static SpeechTask _pendingRankSpeech;

        private static readonly Dictionary<string, string> CityToProvince = new Dictionary<string, string>
        {
            {"内蒙","内蒙古"},{"呼和浩特","内蒙古"},{"包头","内蒙古"},{"赤峰","内蒙古"},{"鄂尔多斯","内蒙古"},
            {"新乡","河南"},{"洛阳","河南"},{"郑州","河南"},{"开封","河南"},{"南阳","河南"},{"商丘","河南"},
            {"哈尔滨","黑龙江"},{"尔滨","黑龙江"},{"齐齐哈尔","黑龙江"},{"长春","吉林"},{"沈阳","辽宁"},{"大连","辽宁"},{"鞍山","辽宁"},
            {"济南","山东"},{"青岛","山东"},{"烟台","山东"},{"石家庄","河北"},{"唐山","河北"},{"保定","河北"},
            {"太原","山西"},{"大同","山西"},{"西安","陕西"},{"咸阳","陕西"},{"宝鸡","陕西"},
            {"南京","江苏"},{"苏州","江苏"},{"无锡","江苏"},{"常州","江苏"},{"杭州","浙江"},{"宁波","浙江"},{"温州","浙江"},
            {"合肥","安徽"},{"芜湖","安徽"},{"福州","福建"},{"厦门","福建"},{"泉州","福建"},{"南昌","江西"},{"赣州","江西"},
            {"武汉","湖北"},{"宜昌","湖北"},{"长沙","湖南"},{"株洲","湖南"},
            {"广州","广东"},{"深圳","广东"},{"佛山","广东"},{"东莞","广东"},{"珠海","广东"},
            {"南宁","广西"},{"桂林","广西"},{"柳州","广西"},{"海口","海南"},{"三亚","海南"},
            {"成都","四川"},{"绵阳","四川"},{"贵阳","贵州"},{"遵义","贵州"},{"昆明","云南"},{"大理","云南"},{"丽江","云南"},
            {"兰州","甘肃"},{"银川","宁夏"},{"西宁","青海"},{"乌鲁木齐","新疆"},{"拉萨","西藏"}
        };

        private static string NormalizeProvince(string name)
        {
            string mapped;
            return CityToProvince.TryGetValue(name, out mapped) ? mapped : name;
        }

        private static bool TryReadRankRow(string raw, out SortedDictionary<int, ProvinceStanding> row)
        {
            row = new SortedDictionary<int, ProvinceStanding>();
            if (IsSelfUiLine(raw)) return false;
            string line = Regex.Replace(raw.Normalize(NormalizationForm.FormKC).Trim(), @"^[^\p{L}\p{N}]+", "");
            var cells = RankCell.Matches(line);
            if (cells.Count == 0 || cells[0].Index != 0) return false;
            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                int rank = int.Parse(cell.Groups[1].Value);
                string province = NormalizeProvince(cell.Groups[2].Value);
                int end = cell.Index + cell.Length;
                int next = i + 1 < cells.Count ? cells[i + 1].Index : line.Length;
                string tail = line.Substring(end, next - end).Trim();
                decimal? score = null;
                if (tail.Length != 0)
                {
                    var scoreMatch = RankScore.Match(tail);
                    decimal value;
                    if (!scoreMatch.Success || !decimal.TryParse(scoreMatch.Groups[1].Value,
                        System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out value)
                        || value > 1000000000000m)
                        return false;
                    string unit = scoreMatch.Groups[2].Value;
                    score = value * (unit == "万" ? 10000m : unit == "亿" ? 100000000m : 1m);
                }
                if (rank > 34 || row.ContainsKey(rank) || row.Values.Any(item => item.Province == province))
                    return false;
                row.Add(rank, new ProvinceStanding { Province = province, Score = score });
            }
            return true;
        }

        private static SortedDictionary<int, ProvinceStanding> ReadRankBoard(List<string> lines)
        {
            var board = new SortedDictionary<int, ProvinceStanding>();
            if (lines == null) return board;
            foreach (string raw in lines)
            {
                SortedDictionary<int, ProvinceStanding> row;
                if (!TryReadRankRow(raw, out row)) continue;
                foreach (var item in row)
                {
                    ProvinceStanding previous;
                    if (board.TryGetValue(item.Key, out previous))
                    {
                        if (previous.Province == item.Value.Province) continue;
                        return new SortedDictionary<int, ProvinceStanding>();
                    }
                    if (board.Values.Any(standing => standing.Province == item.Value.Province))
                        return new SortedDictionary<int, ProvinceStanding>();
                    board.Add(item.Key, item.Value);
                }
            }
            return board;
        }

        private static bool SameRanks(SortedDictionary<int, ProvinceStanding> first, SortedDictionary<int, ProvinceStanding> second)
        {
            if (first == null || first.Count != second.Count) return false;
            return first.Select(item => item.Key + ":" + item.Value.Province)
                .SequenceEqual(second.Select(item => item.Key + ":" + item.Value.Province));
        }

        private static void ResetRankBoard()
        {
            _rankBoard.Clear();
            _scoreFrames.Clear();
            _rankCandidate = null;
            _rankBoardAt = DateTime.MinValue;
            ClearVisibleRanks();
        }

        private static void ClearVisibleRanks()
        {
            _currentRankSummary = "";
            _lastTopProvince = "";
            Interlocked.Exchange(ref _pendingRankSpeech, null);
        }

        private static void ResetGameCommentary()
        {
            SpeechTask queuedReply;
            while (DirectReplies.TryDequeue(out queuedReply)) { }
            ResetRankBoard();
            _lastPlayAt = DateTime.MinValue;
            _lastRankCommentAt = DateTime.MinValue;
            _lastRankMessage = "";
            lock (_teamsLock) _playerTeams.Clear();
            _teamActivity.Clear();
            lock (_recentGiftsLock) _recentGifts.Clear();
            _giftsToComment.Clear();
            Interlocked.Exchange(ref _pendingGiftSpeech, null);
            ClearWelcomes();
            Volatile.Write(ref _giftWaiting, 0);
            Interlocked.Exchange(ref _pendingTimerSpeech, null);
            Interlocked.Exchange(ref _pendingUrgentTimerSpeech, null);
        }

        private static void RecordGameActivity(DateTime now)
        {
            _lastPlayAt = now;
        }

        private static bool HasRecentGameActivity(DateTime now)
        {
            return (now - _lastPlayAt).TotalSeconds <= 45;
        }

        private static string GetRankComment(int rank, int oldRank, SortedDictionary<int, ProvinceStanding> board)
        {
            string province = board[rank].Province;
            ProvinceStanding next;
            if (rank == 1)
                return board.TryGetValue(2, out next)
                    ? string.Format("{0}来到第一，{1}现在第二。咱们一起看看接下来怎么变。", province, next.Province)
                    : province + "来到第一了，这一段榜单有新变化。";
            if (oldRank > 10 && rank <= 10)
                return string.Format("{0}进主榜了，现在第{1}。这波追得漂亮！", province, rank);
            if (rank < 10 && board.TryGetValue(rank + 1, out next))
                return string.Format("{0}追到第{1}了，{2}现在第{3}。两边的朋友，一起来看这段。",
                    province, rank, next.Province, rank + 1);
            return string.Format("{0}从第{1}追到第{2}了，这个名次追得漂亮。", province, oldRank, rank);
        }

        private static string _lastRankMessage = "";
        private static int _rankCycleIdx = 0;

        private static readonly Dictionary<string, string> ProvinceFlavorTags = new Dictionary<string, string>
        {
            { "内蒙古", "草原雄鹰大美内蒙" }, { "重庆", "巴适山城大美重庆" }, { "四川", "天府之国大美四川" },
            { "广东", "靓仔靓女大广东" }, { "黑龙江", "豪爽尔滨大黑龙" }, { "辽宁", "铁血豪情大辽宁" },
            { "吉林", "北国风雪大吉林" }, { "北京", "皇城根下大北京" }, { "上海", "时尚魔都大上海" },
            { "天津", "哏都相声大天津" }, { "山东", "好客齐鲁大山东" }, { "河南", "厚道中原大河南" },
            { "河北", "燕赵豪杰大河北" }, { "山西", "表里山河大山西" }, { "陕西", "十三朝古都大陕西" },
            { "湖北", "九省通衢大湖北" }, { "湖南", "霸蛮热辣大湖南" }, { "江苏", "富庶水乡大江苏" },
            { "浙江", "诗画江南大浙江" }, { "安徽", "徽风皖韵大安徽" }, { "福建", "爱拼会赢大福建" },
            { "江西", "物华天宝大江西" }, { "广西", "山水甲天下大广西" }, { "云南", "彩云之南大云南" },
            { "贵州", "多彩山水大贵州" }, { "海南", "椰风海韵大海南" }, { "甘肃", "河西走廊大甘肃" },
            { "青海", "大美青海湖" }, { "宁夏", "塞上江南大宁夏" }, { "新疆", "丝路明珠大美新疆" },
            { "西藏", "圣洁雪域大西藏" }, { "台湾", "宝岛大台湾" }, { "香港", "东方之珠大香港" },
            { "澳门", "莲花宝地大澳门" }
        };

        private static string FlavorProv(string prov)
        {
            string tag;
            return ProvinceFlavorTags.TryGetValue(prov, out tag) ? tag : ("大美" + prov);
        }

        private static string BuildActiveRankSpotComment(SortedDictionary<int, ProvinceStanding> board)
        {
            if (board == null || board.Count < 2) return null;
            var keys = new List<int>(board.Keys);
            int idx = _rankCycleIdx++;
            int targetRank = keys[idx % keys.Count];
            if (targetRank == 1 && keys.Count > 1) targetRank = keys[1];
            string prov = board[targetRank].Province;
            string fp = FlavorProv(prov);
            string leader = board.ContainsKey(1) ? FlavorProv(board[1].Province) : "第一名";
            int v = (idx / Math.Max(1, keys.Count)) % 3;

            if (targetRank == 2)
            {
                if (v == 0) return string.Format("第2名的{0}紧咬榜首{1}不放！只差一脚油门就能反超第一了，{2}兄弟们冲！", fp, leader, prov);
                if (v == 1) return string.Format("{0}现在排在第二，离第一名{1}就差临门一脚，{2}老乡把赞点起来！", fp, leader, prov);
                return string.Format("榜二{0}正在猛追{1}，这波谁能稳住榜首马上见分晓！", fp, leader);
            }
            if (targetRank == 3)
            {
                if (v == 0) return string.Format("第3名的{0}稳稳守住前三！别让后面追上来，{1}老乡再加把劲冲第二！", fp, prov);
                if (v == 1) return string.Format("{0}卡在第三名很稳，想往第二冲的话点点免费赞就能搭把手！", fp);
                return string.Format("前三席位里{0}势头很猛，{1}的朋友在公屏扣个加油！", fp, prov);
            }
            if (targetRank >= 4 && targetRank <= 7)
            {
                if (v == 0) return string.Format("排在第{0}名的{1}哥哥姐姐稳住啦！离前三就差几步，点赞红棒走起来！", targetRank, fp);
                if (v == 1) return string.Format("{0}目前第{1}名，中游竞争太激烈了，{2}老乡动动手指点个赞！", fp, targetRank, prov);
                return string.Format("第{0}名{1}战队很有机会进前三，大家一起帮家乡抬一手！", targetRank, fp);
            }
            if (targetRank >= 8 && targetRank <= 10)
            {
                if (v == 0) return string.Format("第{0}名的{1}哥哥加油啦！主榜守门员位置很危险，赶紧点赞守住前十！", targetRank, fp);
                if (v == 1) return string.Format("{0}排在第{1}名守住主榜尾巴，后面追兵很多，{2}老铁顶住！", fp, targetRank, prov);
                return string.Format("主榜第{0}名{1}需要火力支援，红仙女棒来一根就能拉稳！", targetRank, fp);
            }
            if (v == 0) return string.Format("目前第{0}名的{1}兄弟在哪里？还在候补区蓄力呢，点个关注加一万票杀进前十！", targetRank, fp);
            if (v == 1) return string.Format("{0}暂时排第{1}，差一点点就进前十主榜了，{2}老乡集合冲一波！", fp, targetRank, prov);
            return string.Format("第{0}名的{1}别掉队，点下方小手柄就能加入{2}一起冲主榜！", targetRank, fp, prov);
        }

        private static void UpdateProvinceRankings(List<string> lines, DateTime now)
        {
            var next = ReadRankBoard(lines);
            if (next.Count < 2)
            {
                _rankCandidate = null;
                ClearVisibleRanks();
                if ((now - _rankBoardAt).TotalSeconds > 6) ResetRankBoard();
                return;
            }

            bool stable = SameRanks(_rankCandidate, next) && (now - _rankCandidateAt).TotalSeconds <= 5;
            var previousFrame = _rankCandidate;
            _rankCandidate = next;
            _rankCandidateAt = now;
            if (!stable)
            {
                if (!SameRanks(_rankBoard, next)) ClearVisibleRanks();
                return;
            }

            var previousBoard = (now - _rankBoardAt).TotalSeconds <= 6
                ? _rankBoard.ToDictionary(item => item.Value.Province)
                : new Dictionary<string, KeyValuePair<int, ProvinceStanding>>();
            int movedRank = 0, oldRank = 0;
            var confirmed = new SortedDictionary<int, ProvinceStanding>();
            foreach (var item in next)
            {
                var observed = item.Value;
                decimal? earlierScore = previousFrame[item.Key].Score;
                decimal? confirmedScore = earlierScore.HasValue && observed.Score.HasValue
                    ? Math.Min(earlierScore.Value, observed.Score.Value) : (decimal?)null;
                KeyValuePair<int, ProvinceStanding> old;
                if (previousBoard.TryGetValue(observed.Province, out old) && item.Key < old.Key
                    && IsActiveTeam(observed.Province, now) && (movedRank == 0 || item.Key < movedRank))
                {
                    movedRank = item.Key;
                    oldRank = old.Key;
                }
                confirmed.Add(item.Key, new ProvinceStanding { Province = observed.Province, Score = confirmedScore });
            }

            _rankBoard = confirmed;
            RememberScores(confirmed, now);
            _rankBoardAt = now;
            ProvinceStanding leader;
            _lastTopProvince = next.TryGetValue(1, out leader) ? leader.Province : "";
            _currentRankSummary = "画面确认排名：" + string.Join("，", next.Take(12)
                .Select(item => string.Format("第{0}名 {1}", item.Key, item.Value.Province)));

            HashSet<string> roomProvs;
            lock (_teamsLock)
                roomProvs = new HashSet<string>(_playerTeams.Values.Where(v => !string.IsNullOrEmpty(v)), StringComparer.OrdinalIgnoreCase);

            // 每隔 10 分钟结合实时榜单生成一段完全不重样的赛况解说，只围绕本场真实有人玩的省份
            if (roomProvs.Count > 0 && (now - _lastMatchTalkAt).TotalMinutes >= 10 && !string.IsNullOrEmpty(_cfg.LlmApiKey))
            {
                _lastMatchTalkAt = now;
                string activeList = string.Join("、", roomProvs);
                string snapRank = string.Join("，", next.Where(item => roomProvs.Contains(item.Value.Province))
                    .Select(item => string.Format("第{0}名 {1}", item.Key, item.Value.Province)));
                int snapSec = _lastTimerSec;
                Task.Run(() =>
                {
                    string prompt = "你是专业游戏直播助播，本场直播间目前真实有人在玩的省份只有【" + activeList + "】。请只围绕这几个有人玩的省份写一段35字以内、全新不重复的赛况带动语（严禁提及没人玩的其它省份）：\n"
                        + (string.IsNullOrEmpty(snapRank) ? ("当前" + activeList + "正在全力冲榜") : snapRank)
                        + (snapSec > 0 ? ("，剩余时间" + snapSec + "秒") : "");
                    string comment = FetchLlmReply(prompt);
                    if (!string.IsNullOrEmpty(comment) && !comment.Trim().Equals("SKIP", StringComparison.OrdinalIgnoreCase) && !IsRecentlySpoken(comment))
                    {
                        RememberSpoken(comment);
                        AppendLog("[🎙 十分钟不重样赛况] " + comment, "#FFD60A");
                        if (_cfg.SpeakEnabled) EnqueueSpeech(new SpeechTask { SpeakText = comment, Excited = true }, 1);
                    }
                });
            }

            // 冷场防冷清已独立移至 CheckColdTalk() 在 ScanTick 中执行，不依赖榜单行数

            if (_lastTimerSec == 0 || roomProvs.Count == 0) return;
            if (movedRank > 0 && (!next.ContainsKey(movedRank) || !roomProvs.Contains(next[movedRank].Province)))
                movedRank = 0;

            // 公屏提问/入队优先让路：有高优公屏话术或18秒内刚回答过观众时，不播常规榜单防止霸屏
            if (movedRank == 0 && (!_qHigh.IsEmpty || !_qMed.IsEmpty || (now - _lastUserInteractionAt).TotalSeconds < 18)) return;
            int minGap = movedRank > 0 ? 18 : 45;
            if ((now - _lastRankCommentAt).TotalSeconds < minGap) return;
            string message = movedRank > 0
                ? GetRankComment(movedRank, oldRank, next)
                : null;
            if (string.IsNullOrEmpty(message))
            {
                var activeStanding = next.FirstOrDefault(item => roomProvs.Contains(item.Value.Province));
                if (activeStanding.Value != null)
                {
                    string activeProv = activeStanding.Value.Province;
                    GiftEvent recentTeamGift;
                    lock (_recentGiftsLock)
                    {
                        recentTeamGift = _recentGifts.LastOrDefault(g =>
                            string.Equals(g.Province, activeProv, StringComparison.OrdinalIgnoreCase)
                            && (now - g.SeenAt).TotalSeconds <= 60);
                    }
                    if (recentTeamGift != null)
                        message = string.Format("咱直播间{0}刚给{1}送了{2}，{1}现在冲在第{3}名啦！{1}的老乡们继续把票顶上去！",
                            recentTeamGift.Viewer, activeProv, recentTeamGift.Gift, activeStanding.Key);
                    else
                        message = string.Format("目前{0}排在第{1}名！{0}的老乡们抓紧点赞上票，咱们再往前冲一冲！",
                            activeProv, activeStanding.Key);
                }
            }
            if (string.IsNullOrEmpty(message)) return;
            if (message == _lastRankMessage && (now - _lastRankCommentAt).TotalSeconds < 90) return;
            _lastRankMessage = message;
            _lastRankCommentAt = now;
            SetSuggestUi(message);
            AppendLog("[赛况解说] " + message, "#FFD60A");
            if (_cfg.SpeakEnabled)
                Interlocked.Exchange(ref _pendingRankSpeech, new SpeechTask { SpeakText = message, ExpiresAtUtc = now.AddSeconds(8) });
        }

        private static readonly Dictionary<string, string> ProvinceGiftRules = new Dictionary<string, string>
        {
            { "红色仙女棒", "红色仙女棒给自己选的省份加一万票。" },
            { "绿色仙女棒", "绿色仙女棒给对手扣一万一千票。" },
            { "魔法镜", "魔法镜召唤超人，三十五秒加三十五万票。" },
            { "能量电池", "能量电池加一百一十万票。" },
            { "爱的爆炸", "爱的爆炸带来永久加速，并加二百二十万票。" },
            { "神秘空投", "神秘空投召唤大圣助阵，加六百六十万票。" },
            { "超能喷射", "超能喷射召唤神龙，加一千六百万票。" }
        };

        private static string FindProvinceGift(string text)
        {
            return ProvinceGiftRules.Keys.FirstOrDefault(text.Contains);
        }

        private static readonly Regex GameJoin = new Regex(@"^\s*(?:(?<viewer>[^:：]{0,40}?)\s*[:：]\s*|(?<viewer>(?!我|我要|我想|我也|刚|刚刚|已经|支持|主播|请问|美女|小姐姐|还没|没有|没|未)[\p{L}\p{N}_总哥姐 ]{1,18}?)\s*)?(?:(?:主播|小姐姐|美女|请问)\s*)?(?:我也?|我?刚(?:刚)?|已经|我要|我想|支持)?\s*(?:成功加入|已加入|加入了|加入|上车|选了|选择|选|投|站|帮|去|进|加)\s*" +
            @"(?<province>" + ProvinceRegex + @")(?:省|市|区)?(?:队|阵营)?(?:一票|一把)?(?:啦|了|呀|啊|冲|加油)*[！!。？?\s]*$", RegexOptions.Compiled);
        private const string EntryNotice = @"(?:(?:进入\s*了?|进\s*了?|加入\s*了?)\s*直播间|进房\s*了?|进来了)";
        private const string ExitNotice = @"(?:(?:已\s*)?(?:离开|退出)\s*了?\s*直播间|离房\s*了?)";
        private static readonly Regex ViewerEntry = new Regex(
            @"^\s*(?:欢迎\s*)?(?<viewer>.{1,40}?)\s*(?:[:：,，、\s]+)?(?:" + EntryNotice + @"|来了|joined)[！!。>》·|\]\s]*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ViewerExit = new Regex(
            @"^\s*(?<viewer>[^:：]{1,40}?)\s*" + ExitNotice + @"[！!。]?\s*$", RegexOptions.Compiled);
        private static readonly Regex GiftNotice = new Regex(
            @"^(?<viewer>[^:：]{1,40}?)\s*[:：]?\s*(?:赠送了|赠送|送出了|送出|送了)\s*(?<gift>\S.*)$", RegexOptions.Compiled);
        private static readonly Regex GiftCombo = new Regex(@"(?:[x×X]\s*([0-9]{1,8}|[一二三四五六七八九十百两lI]{1,6})|(?<=[\u4e00-\u9fff\s])([一二三四五六七八九十两]{1,3}))\s*(?:个|组|连击)?\s*$", RegexOptions.Compiled);

        private static int ParseComboCount(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return 1;
            string s = raw.Trim();
            int val;
            if (int.TryParse(s, out val)) return Math.Max(1, val);
            if (s == "l" || s == "I" || s == "一") return 1;
            if (s == "两" || s == "二") return 2;
            var map = new Dictionary<char, int> { {'一',1},{'二',2},{'两',2},{'三',3},{'四',4},{'五',5},{'六',6},{'七',7},{'八',8},{'九',9} };
            if (s == "十") return 10;
            if (s.StartsWith("十") && s.Length == 2 && map.ContainsKey(s[1])) return 10 + map[s[1]];
            if (s.EndsWith("十") && s.Length == 2 && map.ContainsKey(s[0])) return map[s[0]] * 10;
            if (s.Length == 3 && s[1] == '十' && map.ContainsKey(s[0]) && map.ContainsKey(s[2])) return map[s[0]] * 10 + map[s[2]];
            if (s.Length == 1 && map.ContainsKey(s[0])) return map[s[0]];
            return 1;
        }

        private sealed class GiftEvent
        {
            public string Viewer;
            public string Gift;
            public string Province;
            public int Count;
            public DateTime SeenAt;
            public string Key { get { return Viewer + "\n" + Gift; } }
        }

        private sealed class ScoreFrame
        {
            public DateTime At;
            public Dictionary<string, decimal> Scores;
        }

        private static readonly List<ScoreFrame> _scoreFrames = new List<ScoreFrame>();
        private static readonly List<GiftEvent> _recentGifts = new List<GiftEvent>();
        private static readonly List<GiftEvent> _giftsToComment = new List<GiftEvent>();
        // Keep confirmed gift counts for the capture session, including rows that scroll off screen.
        private static readonly Dictionary<string, int> _visibleGifts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> _publicGiftRows = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static bool _giftBaselineReady;
        private static List<string> _lastGiftChatLines, _lastGiftLines;
        private static readonly Dictionary<string, DateTime> _teamActivity = new Dictionary<string, DateTime>();
        private static readonly Dictionary<string, string> _playerTeams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static SpeechTask _pendingGiftSpeech;
        private static DateTime _lastGiftCommentAt;
        private static int _giftCommentStyle;

        // Names here help split compact gift rows. Explicit notices can carry any legible gift name.
        private static readonly HashSet<string> AdditionalGiftNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "跑车", "超跑", "抖音音符", "音符", "黄色仙女棒", "蓝色仙女棒", "紫色仙女棒", "金色仙女棒", "能力药丸",
            "甜甜圈", "恶魔炸弹", "派对话筒", "金话筒", "草莓甜点", "超级空投", "生命药水", "稀有宝箱", "幸运魔方", "魔方",
            "小花花", "小红花", "向日葵", "手捧花", "花束", "玫瑰花", "真爱玫瑰", "荧光棒", "小啤酒", "奶茶", "烤串",
            "告白气球", "浪漫热气球", "热气球", "气球", "钻戒", "魔法棒", "魔法书", "情书", "千纸鹤", "蛋糕", "生日蛋糕",
            "豪华游轮", "闪耀星辰", "云端城堡", "浪漫马车", "小皇冠", "皇冠", "火箭", "大火箭", "超级火箭", "飞机", "大飞机",
            "礼花筒", "烟花", "烟花秀", "小星星", "大红心", "么么哒", "亲亲", "拥抱", "发财树", "摇钱树", "财神到",
            "招财猫", "金元宝", "锦鲤", "比心兔", "捏捏脸", "奥利给", "粉丝牌", "奖杯", "金牌", "钻石"
        };

        private static readonly Dictionary<string, double> GiftPriceYuan = new Dictionary<string, double>
        {
            {"小心心",0.1},{"棒棒糖",0.1},{"鲜花",0.1},{"小花花",0.1},{"小红花",0.1},{"玫瑰",0.1},{"玫瑰花",0.1},{"粉丝团灯牌",0.1},{"粉丝牌",0.1},{"灯牌",0.1},{"人气票",0.1},{"荧光棒",0.1},{"音符",0.1},{"抖音音符",0.1},
            {"红色仙女棒",0.1},{"绿色仙女棒",0.1},{"黄色仙女棒",0.1},{"蓝色仙女棒",0.1},{"紫色仙女棒",0.1},{"金色仙女棒",0.1},{"仙女棒",0.1},{"大啤酒",0.2},{"小啤酒",0.2},{"啤酒",0.2},{"比心",0.5},{"奶茶",0.5},{"烤串",0.5},{"甜甜圈",0.9},{"魔方",1.0},{"幸运魔方",1.0},
            {"魔法镜",1.9},{"向日葵",1.9},{"情书",2.0},{"千纸鹤",2.9},{"亲吻",5.0},{"亲亲",5.0},{"么么哒",5.2},{"大红心",5.2},{"小皇冠",6.6},{"金话筒",9.9},{"墨镜",9.9},{"能量电池",10.0},{"手捧花",10.0},{"蛋糕",13.1},{"招财猫",16.8},
            {"爱的爆炸",19.9},{"恶魔炸弹",19.9},{"魔法书",28.8},{"皇冠",29.9},{"礼花筒",39.9},{"告白气球",52.0},{"热气球",52.0},{"浪漫热气球",52.0},{"神秘空投",52.0},{"超级空投",52.0},{"钻戒",52.0},{"财神到",66.6},{"烟花",88.8},
            {"跑车",120.0},{"超跑",120.0},{"保时捷",120.0},{"法拉利",120.0},{"兰博基尼",120.0},{"黄金战车",120.0},{"超能喷射",100.0},{"浪漫马车",188.8},{"直升机",299.9},{"私人飞机",300.0},{"大飞机",300.0},{"飞机",300.0},{"摩天轮",300.0},
            {"花海",520.0},{"烟花秀",520.0},{"火箭",500.0},{"大火箭",1000.0},{"超级火箭",2000.0},{"豪华邮轮",600.0},{"豪华游轮",600.0},{"游轮",600.0},{"游艇",600.0},
            {"抖音一号",1000.0},{"抖音1号",1000.0},{"宇宙之心",1888.8},{"梦幻城堡",2888.8},{"浪漫城堡",2888.8},{"云端城堡",2888.8},{"嘉年华",3000.0},{"御龙游侠",3000.0},{"星际战舰",3000.0},{"至尊荣耀",3000.0}
        };

        private static int GetGiftTier(string giftName, out double yuan)
        {
            yuan = 0.1;
            bool knownPrice = false;
            if (!string.IsNullOrEmpty(giftName))
            {
                foreach (var kv in GiftPriceYuan.OrderByDescending(k => k.Key.Length))
                {
                    if (giftName.Contains(kv.Key)) { yuan = kv.Value; knownPrice = true; break; }
                }
            }
            if (knownPrice)
            {
                if (yuan >= 500.0) return 4;
                if (yuan >= 50.0) return 3;
                if (yuan >= 1.5) return 2;
                return 1;
            }
            if (SuperGifts.IsMatch(giftName ?? "")) return 4;
            if (MidGifts.IsMatch(giftName ?? "")) return 3;
            return 1;
        }

        private static VoiceEntry GetSelectedVoice()
        {
            if (_voiceEntries == null || _voiceEntries.Count == 0) return null;
            return _voiceEntries[Math.Max(0, Math.Min(_cfg.VoiceSelectedIndex, _voiceEntries.Count - 1))];
        }

        private static string GetActiveCloneSlot()
        {
            var ve = GetSelectedVoice();
            return ve != null && ve.Engine == "clone" ? ve.VoiceKey : null;
        }

        private static string GetActiveCloneModelId(bool excited = false)
        {
            var ve = GetSelectedVoice();
            if (ve != null && ve.Engine == "clone")
            {
                if (ve.VoiceKey == "VOICE_CLONE_MODEL_2")
                    return !string.IsNullOrWhiteSpace(_cfg.FishModelId2) ? _cfg.FishModelId2.Trim() : (_cfg.FishModelId ?? "");
                return _cfg.FishModelId ?? "";
            }
            return excited && !string.IsNullOrWhiteSpace(_cfg.FishExcitedModelId)
                ? _cfg.FishExcitedModelId.Trim()
                : (_cfg.FishModelId ?? "");
        }

        private static string GetCloneCacheDir(string cloneSlot)
        {
            if (cloneSlot == "VOICE_CLONE_MODEL_2")
                return System.IO.Path.Combine(BaseDir, "voices", "cache_voice_2");
            if (cloneSlot == "VOICE_CLONE_MODEL_1")
                return System.IO.Path.Combine(BaseDir, "voices", "cache_male");
            return System.IO.Path.Combine(BaseDir, "voices", "fish_cache");
        }

        private static bool HasFishCache(string text, bool excited = false)
        {
            string modelId = GetActiveCloneModelId(excited);
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(modelId)) return false;
            string cacheDir = GetCloneCacheDir(GetActiveCloneSlot());
            string keyHash = BitConverter.ToString(System.Security.Cryptography.MD5.Create().ComputeHash(Encoding.UTF8.GetBytes(modelId + "|" + text))).Replace("-", "");
            string cacheFile = System.IO.Path.Combine(cacheDir, keyHash + ".wav");
            if (File.Exists(cacheFile) && new FileInfo(cacheFile).Length > 1000) return true;
            string legacyFile = System.IO.Path.Combine(BaseDir, "voices", "fish_cache", keyHash + ".wav");
            return File.Exists(legacyFile) && new FileInfo(legacyFile).Length > 1000;
        }

        private static void RecordNameForLearning(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length < 2 || Regex.IsMatch(name, "^(老铁|老板|新朋友|未知)$")) return;
            bool isF;
            string title = FormatHonorific(name, out isF);
            string phrase = isF
                ? string.Format("欢迎{0}来到直播间！快选你的家乡战队一起冲榜吧！", title)
                : string.Format("欢迎我{0}来到直播间！有{0}坐镇今天排面拉满！", title);
            string status = HasFishCache(phrase) ? "✅ 已会读" : "❌ 待生成";
            Task.Run(() =>
            {
                lock (_nameDbLock)
                {
                    try
                    {
                        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(NameDbPath));
                        var lines = File.Exists(NameDbPath)
                            ? new List<string>(File.ReadAllLines(NameDbPath, Encoding.UTF8))
                            : new List<string>();
                        lines.RemoveAll(l => string.IsNullOrWhiteSpace(l) || l.StartsWith("#"));
                        int idx = lines.FindIndex(l => l.StartsWith(name + " | "));
                        string row = string.Format("{0} | {1} | {2} | {3:yyyy-MM-dd HH:mm}", name, phrase, status, DateTime.Now);
                        if (idx >= 0) lines[idx] = row;
                        else lines.Insert(0, row);
                        if (lines.Count > 1000) lines.RemoveRange(1000, lines.Count - 1000);
                        var output = new List<string> { "# 人名自动学习库（最多1000人 | ✅=已学会本地秒播，❌=凌晨3点自动学习）" };
                        output.AddRange(lines);
                        File.WriteAllLines(NameDbPath, output, Encoding.UTF8);
                    }
                    catch { }
                }
            });
        }

        private static readonly string TopSurnames = "王李张刘陈杨黄赵周吴徐孙马朱胡林郭何高罗郑梁谢宋唐许韩冯邓曹彭曾肖萧田董潘袁蔡蒋余于杜叶程魏苏吕丁任沈姚卢傅钟姜崔谭廖范汪陆金石戴贾韦夏邱方侯邹熊孟秦白江阎薛尹段雷黎史龙陶贺顾毛郝龚邵万钱严赖覃洪武莫孔易";
        private static readonly Regex FemaleNameRegex = new Regex(@"(小美|小猫|喵|仙女|女神|宝贝|甜心|糖糖|朵朵|萌萌|公主|丫头|妹|姐|姐姐|阿姨|闺蜜|宝妈|姑娘|美女|美美|莉|娜|婷|敏|静|洁|雪|梅|兰|琳|雅|莹|雯|佳|琪|瑶|欣|怡|茜|萱|薇|梦|娇|婉|柔|菲|颖|芳|丽|燕|霞|娟|琴|萍|玲)");

        public static string FormatHonorific(string name, out bool isFemale)
        {
            isFemale = false;
            if (string.IsNullOrWhiteSpace(name)) return "老板";
            isFemale = FemaleNameRegex.IsMatch(name);
            // 本身已经带“总/哥/姐”尊称的直接保留（如 王总、L总、用户姐姐）
            if (Regex.IsMatch(name, @"(?:总|哥|姐|姐姐|女神|老板)$"))
                return name;
            // 默认随机“用户xxxx”昵称不要叫成“用总”
            if (Regex.IsMatch(name, @"^(?:抖音|微信|手机)?用户[\dA-Za-z_]*$"))
                return isFemale ? "小姐姐" : "老板";
            string first = name.Substring(0, 1).ToUpperInvariant();
            if (isFemale)
                return TopSurnames.Contains(first) ? (first + "姐") : (name + "姐姐");
            // “小王/老张”取第二字姓氏叫“王总/张总”；“大伟/阿强/小强”保留原名+老板，避免叫成“小总/大总/阿总”
            if ((first == "小" || first == "大" || first == "老" || first == "阿") && name.Length >= 2)
            {
                string second = name.Substring(1, 1);
                if ((first == "小" || first == "老") && TopSurnames.Contains(second))
                    return second + "总";
                return name + "老板";
            }
            // 英文名取首字母+总（如 LIDE -> L总），常见姓氏取姓氏+总（如 黄八天 -> 黄总）；非姓氏中文昵称保留原名+老板避免截断认错
            if ((first[0] >= 'A' && first[0] <= 'Z') || (first[0] >= '0' && first[0] <= '9'))
                return first + "总";
            if (first[0] >= 0x4e00 && first[0] <= 0x9fff)
            {
                if (first == "萧") first = "肖";
                if (TopSurnames.Contains(first)) return first + "总";
                return name.Length <= 4 ? (name + "老板") : name;
            }
            return name;
        }

        private static readonly string[] MaleTitleSuffixes = new[] { "总", "哥", "老大", "老板" };

        public static string SmartGuestGreeting(string name, out string cachedFallback)
        {
            cachedFallback = "欢迎老板回家！";
            if (string.IsNullOrEmpty(name)) return cachedFallback;
            _noGiftStreak++;
            if (_noGiftStreak >= 4 || (DateTime.UtcNow - _lastMoodGiftAt).TotalMinutes >= 3) _moodLevel = -1;

            bool isFemale;
            string title = FormatHonorific(name, out isFemale);
            RecordNameForLearning(name);

            string baseGreet = isFemale
                ? string.Format("欢迎{0}来到直播间！快选你的家乡战队一起冲榜吧！", title)
                : string.Format("欢迎我{0}来到直播间！有{0}坐镇今天排面拉满！", title);
            cachedFallback = baseGreet;

            if (isFemale)
            {
                if (!HasFishCache(baseGreet) && DateTime.Now < _fishCooldownUntil && HasFishCache("欢迎小姐姐来到直播间！"))
                    return "欢迎小姐姐来到直播间！";
                string[] femVars = new[]
                {
                    baseGreet,
                    string.Format("欢迎{0}回家！快选个家乡省队，姐妹们一起把票顶上去！", title),
                    string.Format("哎呀{0}来啦！快坐前排，点个赞给家乡加把油！", title)
                };
                string pickF = femVars[_rng.Next(femVars.Length)];
                return (HasFishCache(pickF) || DateTime.Now >= _fishCooldownUntil) ? pickF : baseGreet;
            }

            // 灵活称呼：王总 / 王哥 / 王老大 / 王老板 轮换，有本地缓存兜底绝不哑火
            string flexTitle = title;
            if (title.Length == 2 && title.EndsWith("总") && !Regex.IsMatch(title, @"^[A-Z0-9]总$"))
            {
                string stem = title.Substring(0, 1);
                flexTitle = stem + MaleTitleSuffixes[_rng.Next(MaleTitleSuffixes.Length)];
            }
            string[] maleVars = new[]
            {
                baseGreet,
                string.Format("欢迎我{0}光临直播间！快选好家乡战队，咱们一起把榜一抢下来！", flexTitle),
                string.Format("{0}来啦！今天有{0}坐镇，咱们这局直接起飞，欢迎回家！", flexTitle),
                string.Format("热烈欢迎我{0}！点个免费关注不迷路，咱们一边唠嗑一边冲榜！", flexTitle)
            };
            string pickM = maleVars[NextRand(maleVars.Length)];
            if (HasFishCache(pickM)) return pickM;
            if (HasFishCache(baseGreet) && DateTime.Now < _fishCooldownUntil) return baseGreet;
            return HasFishCache(baseGreet) && NextRand(2) == 0 ? baseGreet : pickM;
        }

        public static string SmartGuestGreeting(string name)
        {
            string fb;
            return SmartGuestGreeting(name, out fb);
        }

        private static bool IsKnownGiftName(string name)
        {
            if (ProvinceGiftRules.ContainsKey(name) || AdditionalGiftNames.Contains(name)) return true;
            return name != "礼物" && new[] { SuperGifts, MidGifts, SmallGifts }
                .Any(rule => { var match = rule.Match(name); return match.Success && match.Length == name.Length; });
        }

        private static string FindKnownGiftSuffix(string text)
        {
            var names = ProvinceGiftRules.Keys.Concat(AdditionalGiftNames);
            foreach (var rule in new[] { SuperGifts, MidGifts, SmallGifts })
                names = names.Concat(rule.Matches(text).Cast<Match>()
                    .Where(match => match.Value != "礼物" && match.Index + match.Length == text.Length)
                    .Select(match => match.Value));
            return names.Where(name => text.EndsWith(name, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(name => name.Length).FirstOrDefault();
        }

        private static string CleanGiftDisplayName(string value)
        {
            string name = value.Trim(' ', '。', '！', '!', '「', '」', '【', '】', '“', '”');
            name = Regex.Replace(name, @"(?<=[\u4e00-\u9fff])\s+(?=[\u4e00-\u9fff])", "");
            name = Regex.Replace(name, @"\s*[x×X][lI|]\s*$", "").Trim();
            if (name.Length == 0 || name.Length > 28 || !name.Any(char.IsLetter)
                || !Regex.IsMatch(name, @"^[\p{L}\p{N}\p{M} ·&'\-()❤♥]+$")
                || Regex.IsMatch(name, @"^(?:没送|不送|送礼指南|礼物规则|说点什么)|(?:块钱|多少元|抖币)$|^(?:[0-9.,一二两三四五六七八九十百千万零〇]+)\s*(?:元|块|人民币|音浪)$"))
                return null;
            return name;
        }

        private static GiftEvent ReadGiftEvent(string raw, bool giftRegion, DateTime now)
        {
            if (IsSelfUiLine(raw)) return null;
            string line = raw.Normalize(NormalizationForm.FormKC).Trim().TrimEnd('。', '！', '!');
            if (Regex.IsMatch(line, @"^(?:本场|累计|礼物榜|贡献榜|礼物飘屏|等待|说明|规则)|[？?]") || (!GiftNotice.IsMatch(line) && Regex.IsMatch(line, @"怎么|多少|什么用|有什么用|规则|介绍"))) return null;
            var notice = GiftNotice.Match(line);
            string content = notice.Success ? notice.Groups["gift"].Value : line;
            var combo = GiftCombo.Match(content);
            string label = (combo.Success ? content.Substring(0, combo.Index) : content).Trim();
            string viewer, gift;
            if (notice.Success)
            {
                viewer = notice.Groups["viewer"].Value;
                gift = CleanGiftDisplayName(label);
                if (gift == null || (!combo.Success && !IsKnownGiftName(gift))) return null;
            }
            else
            {
                if (!giftRegion || line.Contains(":") || line.Contains("：")) return null;
                gift = FindKnownGiftSuffix(label);
                if (gift == null) return null;
                viewer = label.Substring(0, label.Length - gift.Length);
                viewer = Regex.Replace(viewer, @"^\s*(?:第\s*\d+\s*名|\d+\s+)\s*", "");
            }

            viewer = CleanViewerName(viewer, "");
            if (viewer.Length == 0 || !viewer.Any(char.IsLetterOrDigit) || Regex.IsMatch(viewer, @"^\d+$|^(?:礼物|送礼|规则|说明|介绍|点击|榜单|贡献榜|本场|累计)$")) return null;
            string rawCombo = combo.Groups[1].Success ? combo.Groups[1].Value : combo.Groups[2].Value;
            int count = combo.Success ? ParseComboCount(rawCombo) : 1;
            return count > 0 ? new GiftEvent { Viewer = viewer, Gift = gift, Count = count, SeenAt = now } : null;
        }

        private static readonly Dictionary<string, DateTime> _thankedGiftAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static void AddGiftRows(List<string> lines, bool giftRegion, DateTime now,
            Dictionary<string, GiftEvent> frame, List<string> order)
        {
            if (lines == null) return;
            foreach (string rawLine in lines)
            {
                string line = NormalizeOcrText(rawLine);
                var item = ReadGiftEvent(line, giftRegion, now);
                if (item == null) continue;
                GiftEvent previous;
                if (!frame.TryGetValue(item.Key, out previous))
                {
                    order.Add(item.Key);
                    frame.Add(item.Key, item);
                }
                else if (item.Count > previous.Count) frame[item.Key] = item;
            }
        }

        private static readonly Regex DonorBoardTitle = new Regex(@"^(?:本场)?(?:送礼榜|贡献榜|礼物榜)", RegexOptions.Compiled);
        private static readonly Regex DonorBoardRow = new Regex(
            @"^(?:(?:本场)?(?:送礼榜|贡献榜|礼物榜)\s*:?\s*)?(?:第\s*(?<rank>\d{1,2})\s*名|榜(?<word>[一二三四五六七八九十])|(?<bare>\d{1,2})[.、]?)\s*(?<viewer>[^:：]+?)\s+(?<points>[0-9][0-9,]*(?:\.[0-9]+)?)\s*(?:票|分|元|抖币|音浪|贡献值|积分)?$",
            RegexOptions.Compiled);
        private static SortedDictionary<int, string> _observedDonorRanks = new SortedDictionary<int, string>();
        private static Dictionary<string, string> _observedDonorPoints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static string _lastDonor1 = "", _lastDonor2 = "";
        private static DateTime _lastDonorSpeakAt = DateTime.MinValue;

        private static void ReadVisibleDonorBoard(List<string> giftLines)
        {
            var ranks = new SortedDictionary<int, string>();
            var pointsMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (giftLines != null)
            {
                bool hasHeading = giftLines.Any(line => DonorBoardTitle.IsMatch(line));
                foreach (string raw in giftLines)
                {
                    var row = DonorBoardRow.Match(raw.Normalize(NormalizationForm.FormKC).Trim());
                    if (!row.Success || (row.Groups["bare"].Success && !hasHeading)) continue;
                    int rank;
                    if (!int.TryParse(row.Groups["rank"].Value + row.Groups["bare"].Value, out rank))
                        rank = Array.IndexOf(MinuteNames, row.Groups["word"].Value);
                    if (rank < 1 || rank > 99 || ranks.ContainsKey(rank)) continue;
                    string name = CleanViewerName(row.Groups["viewer"].Value, "");
                    if (name.Length > 0 && !ranks.Values.Contains(name))
                    {
                        ranks.Add(rank, name);
                        pointsMap[name] = row.Groups["points"].Value;
                    }
                }
            }
            _observedDonorRanks = ranks;
            _observedDonorPoints = pointsMap;
            var now = DateTime.UtcNow;
            if (_cfg.SpeakEnabled && (now - _lastDonorSpeakAt).TotalSeconds >= 30)
            {
                string d1, d2;
                if (ranks.TryGetValue(1, out d1) && d1 != _lastDonor1)
                {
                    _lastDonor1 = d1;
                    _lastDonorSpeakAt = now;
                    string msg = string.Format("欢迎咱们榜一大哥{0}上车坐镇！有榜一大哥在排面直接拉满！", d1);
                    AppendLog("[👑 榜一大哥] " + msg, "#FFD60A");
                    EnqueueSpeech(new SpeechTask { SpeakText = msg, Excited = true }, 1);
                }
                else if (ranks.TryGetValue(2, out d2) && d2 != _lastDonor2)
                {
                    _lastDonor2 = d2;
                    _lastDonorSpeakAt = now;
                    string msg = string.Format("感谢榜二哥{0}持续冲榜！离榜一就差临门一脚啦！", d2);
                    AppendLog("[👑 榜二大哥] " + msg, "#FFD60A");
                    EnqueueSpeech(new SpeechTask { SpeakText = msg }, 1);
                }
            }
        }

        private static readonly Regex DisallowedLiveReply = new Regex(
            @"金额|花了|才(?:刷|送)|只(?:刷|送)了|(?:赶紧|快|必须|至少|再)(?:刷|送|上票|打赏)|(?:[0-9一二两三四五六七八九十百千万]+)\s*(?:块钱|元|抖币)|(?:榜一|榜二|榜三).*?(?:比|太少|不够)|礼物.*?(?:点名|不够|比一比)",
            RegexOptions.Compiled);

        private static Dictionary<string, int> _prevChatGiftCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> _giftMissingSince = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static HashSet<string> FindAdditionalGiftRows(List<string> chatLines, DateTime now)
        {
            var additional = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var occurrences = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (chatLines != null)
            {
                foreach (string rawLine in chatLines)
                {
                    var item = ReadGiftEvent(NormalizeOcrText(rawLine), false, now);
                    if (item == null) continue;
                    string key = item.Key + "\n" + item.Count;
                    int count;
                    occurrences.TryGetValue(key, out count);
                    occurrences[key] = ++count;
                }
            }
            foreach (var kv in occurrences)
            {
                int prev;
                _prevChatGiftCounts.TryGetValue(kv.Key, out prev);
                if (kv.Value > prev)
                    additional.Add(kv.Key.Split('\n')[0]);
            }
            _prevChatGiftCounts = occurrences;
            return additional;
        }

        private static void ProcessGiftFrame(List<string> chatLines, List<string> giftLines, DateTime now, bool baseline = false)
        {
            var frame = new Dictionary<string, GiftEvent>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            ReadVisibleDonorBoard(giftLines);
            AddGiftRows(giftLines, true, now, frame, order);
            AddGiftRows(chatLines, false, now, frame, order);
            var additionalRows = FindAdditionalGiftRows(chatLines, now);

            _recentGifts.RemoveAll(item => (now - item.SeenAt).TotalSeconds > 12);
            // 若某个礼物已经离开屏幕超过 3 秒，清除它的在屏旧计数，确保几分钟后再送能重新识别
            foreach (var existingKey in _visibleGifts.Keys.ToList())
            {
                if (!frame.ContainsKey(existingKey))
                {
                    DateTime missAt;
                    if (!_giftMissingSince.TryGetValue(existingKey, out missAt))
                        _giftMissingSince[existingKey] = now;
                    else if ((now - missAt).TotalSeconds >= 3)
                    {
                        _visibleGifts.Remove(existingKey);
                        _giftMissingSince.Remove(existingKey);
                    }
                }
                else
                {
                    _giftMissingSince.Remove(existingKey);
                }
            }
            foreach (string key in order)
            {
                var item = frame[key];
                int previous;
                _visibleGifts.TryGetValue(item.Key, out previous);
                _visibleGifts[item.Key] = Math.Max(item.Count, previous);
                string normGiftKey = StripPunctuation(item.Viewer) + "|" + StripPunctuation(item.Gift) + "|" + item.Count;
                DateTime lastAt;
                // 仅用 5 秒短防抖防止 OCR 闪断 1 帧误重谢；超过 5 秒且离屏重现/同屏新增/连击递增都算新礼物
                bool flickerSame = _thankedGiftAt.TryGetValue(normGiftKey, out lastAt) && (now - lastAt).TotalSeconds < 5;
                if (baseline || (item.Count <= previous && !additionalRows.Contains(key)) || (flickerSame && !additionalRows.Contains(key))) continue;
                if (_thankedGiftAt.Count > 300)
                {
                    foreach (var oldK in _thankedGiftAt.Where(kv => (now - kv.Value).TotalMinutes > 5).Select(kv => kv.Key).ToList())
                        _thankedGiftAt.Remove(oldK);
                }
                _thankedGiftAt[normGiftKey] = now;
                _statGifts++;
                _viewerMemory.RememberGift(item.Viewer, item.Gift, now);
                CheckViewerMemory();
                if (ProvinceGiftRules.ContainsKey(item.Gift) || _playerTeams.ContainsKey(item.Viewer) || !string.IsNullOrEmpty(_viewerMemory.Find(item.Viewer).LastProvince))
                {
                    RecordGameActivity(now);
                    string province;
                    if (!_playerTeams.TryGetValue(item.Viewer, out province) || string.IsNullOrEmpty(province))
                        province = _viewerMemory.Find(item.Viewer).LastProvince;
                    if (!string.IsNullOrEmpty(province))
                    {
                        item.Province = province;
                        _playerTeams[item.Viewer] = province;
                        _teamActivity[province] = now;
                    }
                }
                lock (_recentGiftsLock)
                {
                    _recentGifts.Add(item);
                    if (_recentGifts.Count > 200) _recentGifts.RemoveRange(0, _recentGifts.Count - 200);
                }
                var existingPending = _giftsToComment.FirstOrDefault(g => string.Equals(g.Key, item.Key, StringComparison.OrdinalIgnoreCase));
                if (existingPending != null)
                {
                    existingPending.Count = Math.Max(existingPending.Count, item.Count);
                    existingPending.SeenAt = now;
                }
                else
                {
                    _giftsToComment.Add(item);
                }
                string detected = "[礼物记录] " + item.Viewer + " · " + item.Gift
                    + (item.Province == null ? "" : " · " + item.Province + "阵营");
                if (_lblMsg != null) SetMsgUi(detected, "#FF9F0A");
                AppendLog(detected, "#FF9F0A");
                UpdateStatsText();
            }
            CommentOnGift(now);
        }

        private static void RememberScores(SortedDictionary<int, ProvinceStanding> board, DateTime now)
        {
            _scoreFrames.RemoveAll(frame => (now - frame.At).TotalSeconds > 18);
            if (board.Values.Any(item => item.Score.HasValue))
                _scoreFrames.Add(new ScoreFrame
                {
                    At = now,
                    Scores = board.Values.Where(item => item.Score.HasValue).ToDictionary(item => item.Province, item => item.Score.Value)
                });
        }

        private static bool SawFasterScoring(GiftEvent gift, DateTime now)
        {
            if (gift.Province == null || gift.Gift == "绿色仙女棒" || _currentRankSummary.Length == 0) return false;
            // Another visible gift for this team makes the increase ambiguous.
            if (_recentGifts.Any(other => other != gift && (other.Province == gift.Province || (other.Province == null && ProvinceGiftRules.ContainsKey(other.Gift)))
                && Math.Abs((other.SeenAt - gift.SeenAt).TotalSeconds) <= 6)) return false;

            var beforeGift = _scoreFrames.LastOrDefault(frame => frame.At < gift.SeenAt && frame.Scores.ContainsKey(gift.Province));
            var afterGift = _scoreFrames.LastOrDefault(frame => frame.At > gift.SeenAt && frame.Scores.ContainsKey(gift.Province));
            if (beforeGift == null || afterGift == null || (gift.SeenAt - beforeGift.At).TotalSeconds > 4
                || (now - afterGift.At).TotalSeconds > 4 || (afterGift.At - gift.SeenAt).TotalSeconds < 1) return false;
            var earlier = _scoreFrames.FirstOrDefault(frame => (beforeGift.At - frame.At).TotalSeconds >= 2
                && (beforeGift.At - frame.At).TotalSeconds <= 8 && frame.Scores.ContainsKey(gift.Province));
            if (earlier == null) return false;

            decimal baselinePeriod = (decimal)(beforeGift.At - earlier.At).TotalSeconds;
            decimal postPeriod = (decimal)(afterGift.At - beforeGift.At).TotalSeconds;
            decimal natural = Math.Max(0m, beforeGift.Scores[gift.Province] - earlier.Scores[gift.Province]);
            decimal observed = afterGift.Scores[gift.Province] - beforeGift.Scores[gift.Province];
            // Account for simultaneous changes in the automatic growth of other teams.
            var peers = beforeGift.Scores.Keys.Where(team => team != gift.Province
                && earlier.Scores.ContainsKey(team) && afterGift.Scores.ContainsKey(team)).ToList();
            if (peers.Count == 0) return false;
            decimal teamRate = natural / baselinePeriod;
            decimal sharedExtraRate = peers.Select(team =>
            {
                decimal earlierRate = (beforeGift.Scores[team] - earlier.Scores[team]) / baselinePeriod;
                decimal laterRate = (afterGift.Scores[team] - beforeGift.Scores[team]) / postPeriod;
                decimal extraRate = Math.Max(0m, laterRate - Math.Max(0m, earlierRate));
                return earlierRate > 0m ? Math.Max(extraRate, teamRate * (extraRate / earlierRate)) : extraRate;
            }).Max();
            decimal expected = (teamRate + sharedExtraRate) * postPeriod;
            return observed > expected + Math.Max(1500m, expected * 0.5m);
        }

        private static void CommentOnGift(DateTime now, bool immediate = false)
        {
            _giftsToComment.RemoveAll(item => (now - item.SeenAt).TotalSeconds > 12);
            Volatile.Write(ref _giftWaiting, _cfg.SpeakEnabled && _giftsToComment.Count > 0 ? 1 : 0);
            if (_giftsToComment.Count == 0 || Volatile.Read(ref _pendingGiftSpeech) != null
                || (!immediate && (now - _lastGiftCommentAt).TotalSeconds < 2.5)) return;

            var first = _giftsToComment[0];
            double age = (now - first.SeenAt).TotalSeconds;
            bool compareScore = first.Province != null && first.Gift != "绿色仙女棒";
            bool accelerated = compareScore && age >= 1.25 && SawFasterScoring(first, now);
            // 等连击稳定后统一播报一次；直推礼物立即响应不干等
            if (!immediate && !accelerated && age < (compareScore ? 2.8 : 1.2)) return;

            var ready = _giftsToComment.TakeWhile(item => immediate || (now - item.SeenAt).TotalSeconds >= 0.3).Take(3).ToList();
            if (ready.Count == 0) return;
            _giftsToComment.RemoveRange(0, ready.Count);
            _lastGiftCommentAt = now;

            double yuan;
            int tier = GetGiftTier(first.Gift, out yuan);
            _noGiftStreak = 0;
            _lastMoodGiftAt = DateTime.UtcNow;
            _moodLevel = 1;
            foreach (var r in ready) RecordNameForLearning(r.Viewer);

            string message;
            if (ready.Count > 1)
                message = "哈哈哈！太开心了！" + string.Join("，", ready.Select(item => item.Viewer + "的" + item.Gift)) + "，都收到了，谢谢大哥们！";
            else
                message = BuildGiftReplyMessage(first.Viewer, first.Gift, first.Province, accelerated, first.Count);

            SetSuggestUi(message);
            AppendLog("[礼物回应] " + message, tier >= 3 ? "#FFD60A" : "#64D2FF");
            if (_cfg.SpeakEnabled)
                Interlocked.Exchange(ref _pendingGiftSpeech, new SpeechTask
                {
                    UseWav = true,
                    WavDir = System.IO.Path.Combine(Voice2Root, "03_游戏礼物"),
                    WavKeyword = ready.Count == 1 ? first.Gift : null,
                    SpeakText = message,
                    Excited = tier >= 3,
                    ExpiresAtUtc = now.AddSeconds(45)
                });
            Volatile.Write(ref _giftWaiting, _cfg.SpeakEnabled && _giftsToComment.Count > 0 ? 1 : 0);
        }

        private static bool IsActiveTeam(string province, DateTime now)
        {
            DateTime at;
            return _teamActivity.TryGetValue(province, out at) && (now - at).TotalSeconds <= 45;
        }

        public static string BuildGiftReplyMessage(string viewer, string gift, string province, bool accelerated, int count = 1)
        {
            double yuan;
            int tier = GetGiftTier(gift, out yuan);
            int idx = _giftCommentStyle++;
            bool isF;
            string who = string.IsNullOrWhiteSpace(viewer) ? "老板" : FormatHonorific(viewer, out isF);
            string giftDesc = count > 1 ? string.Format("连送{0}个{1}", count, gift) : gift;
            if (accelerated)
                return string.Format("哈哈收到{0}的{1}，太谢谢啦！{2}这边这几秒涨得飞快！", who, giftDesc, province);
            if (tier >= 4)
                return string.Format("哈哈哈！！全体起立！！感谢超级神豪{0}砸出的{1}！！直接封神登顶，老板大气到家了，祝发大财！！", who, giftDesc);
            if (tier >= 3)
                return string.Format("哈哈哇塞！！感谢{0}大气送出的{1}！！这排面直接起飞，全场兄弟把六六六扣在公屏上！！", who, giftDesc);
            if (tier == 2)
                return string.Format("哈哈谢谢{0}送出的{1}！心情一下子亮起来了，太感谢啦！", who, giftDesc);

            string g = gift ?? "";
            if (g.Contains("红") && g.Contains("仙女棒"))
            {
                string[] redLines = new[]
                {
                    string.Format("谢谢{0}的红色仙女棒！直接给家乡加上一万票，太给力啦！", who),
                    string.Format("收到{0}送出的红仙女棒！一万票稳稳入账，咱们继续往上冲！", who),
                    string.Format("感谢{0}老板的红仙女棒，一毛钱加一万票太划算了，谢谢支持！", who)
                };
                return redLines[idx % redLines.Length];
            }
            if (g.Contains("绿") && g.Contains("仙女棒"))
            {
                string[] greenLines = new[]
                {
                    string.Format("哇！谢谢{0}的绿仙女棒，直接给对面扣掉一万一千票，偷家成功！", who),
                    string.Format("收到{0}老板的绿仙女棒！对手瞬间少一万一，这波操作太秀了！", who),
                    string.Format("感谢{0}送出的绿仙女棒，精准给对手减速一万一千票！", who)
                };
                return greenLines[idx % greenLines.Length];
            }
            string[] variedSmall = new[]
            {
                string.Format("谢谢{0}送出的{1}！每一份支持都记在心里，咱们一起冲榜！", who, giftDesc),
                string.Format("收到{0}的{1}啦！有你在直播间太暖心了，点赞别停哦！", who, giftDesc),
                string.Format("感谢{0}投喂的{1}！主播开心得都要唱起来啦！", who, giftDesc),
                string.Format("哇，谢谢{0}的{1}！祝你今天心情美美哒，顺手点个关注不迷路！", who, giftDesc),
                string.Format("收到{0}送来的{1}，这波排面安排上了，继续给家乡加油！", who, giftDesc),
                string.Format("太谢谢{0}的{1}啦！直播间因为有你热闹多了！", who, giftDesc),
                string.Format("感谢{0}的{1}支持！祝发大财，咱们把榜单抬起来！", who, giftDesc),
                string.Format("收到{0}的{1}，比心比心！点个免费关注就是自家人啦！", who, giftDesc)
            };
            return variedSmall[idx % variedSmall.Length];
        }

        private static void CheckViewerMemory()
        {
            if (_viewerMemory.SaveFailed && !_memoryWarningShown)
            {
                _memoryWarningShown = true;
                AppendLog("[观众记忆] 本地文件暂时无法读写，本次仍可继续使用助播。", "#FF9F0A");
            }
        }

        private static bool TrySupporterWelcome(string name, ViewerProfile profile, DateTime now, out string message)
        {
            message = null;
            string key = "supporter:" + name;
            lock (_cooldownLock)
            {
                DateTime last;
                if (string.IsNullOrEmpty(profile.LastGift)
                    || (_welcomeCooldown.TryGetValue(key, out last) && (now - last).TotalMinutes < 3))
                    return false;
                if (_welcomeCooldown.Count > 200)
                {
                    foreach (var oldK in _welcomeCooldown.Where(kv => (now - kv.Value).TotalMinutes > 10).Select(kv => kv.Key).ToList())
                        _welcomeCooldown.Remove(oldK);
                }
                _welcomeCooldown[key] = now;
            }
            bool isFem;
            string address = FormatHonorific(name, out isFem);
            switch (_supporterWelcomeStyle++ % 3)
            {
                case 0: message = address + "回来啦！来，老地方，欢迎回家！"; break;
                case 1: message = "哎，" + address + "回来了！好久不见，来坐！"; break;
                default: message = address + "，看到你啦！今天又见面了，欢迎回来！"; break;
            }
            return true;
        }

        private static string GetJoinWelcome(string name, string province, int rank, int style)
        {
            if (rank == 1) return province + "这边来新队友了，榜首先稳一稳，点赞也能助力。";
            if (rank > 10) return string.Format("{0}这边多了一位，现在第{1}，咱们慢慢往前十追。", province, rank);
            switch (style % 3)
            {
                case 0: return string.Format("{0}来{1}这边啦，欢迎。", name, province);
                case 1: return province + "又来一位队友，咱们一起给家乡加把劲。";
                default: return string.Format("{1}多了一位队友。想帮家乡的朋友，点个赞就好。", name, province);
            }
        }

        public static string PickWarmupWav()
        {
            // 按当前真实场景严格选词：
            // 1) 无人加入游戏（即使榜单上有人在看）：只播「进房引导/小手柄选省/基础玩法」，绝不催大礼、绝不瞎报倒计时30秒或上一局第一名
            // 2) 已有人加入游戏：只围绕真实在玩的省份（activeProvs）播战况/规则/拉票，并过滤与当前时间不符的话术
            var activeProvs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lock (_teamsLock)
                foreach (var p in _playerTeams.Values) if (!string.IsNullOrEmpty(p)) activeProvs.Add(p);

            var allCandidates = new List<string>();
            var dirs = new List<string>();
            // 彻底剔除 15~25 秒“说相声”长段子（05_游戏规则长句百科 / 04_高情商暗示上票催票），冷场只播 3~5 秒短句
            string dJoin = System.IO.Path.Combine(Voice2Root, "04_进房欢迎");
            if (Directory.Exists(dJoin)) dirs.Add(dJoin);
            if (activeProvs.Count > 0 && _rankBoard.Count > 0)
            {
                string d0 = System.IO.Path.Combine(Voice2Root, "01_日常回复");
                if (Directory.Exists(d0)) dirs.Add(d0);
            }
            foreach (var dir in dirs)
            {
                foreach (var w in Directory.GetFiles(dir, "*.wav"))
                {
                    string fn = System.IO.Path.GetFileNameWithoutExtension(w);
                    if (Regex.IsMatch(fn, @"夸我|大姐您|我姐|谢谢大姐|凌晨两点|上一局第一名|嗓子眼|喊哑|主播嗓子|润润嗓子")) continue;
                    if (fn.Contains("倒计时最后三十秒") && (_lastTimerSec <= 0 || _lastTimerSec > 45)) continue;
                    if (_rankBoard.Count == 0 && Regex.IsMatch(fn, @"主榜|候补|排第几|后头那个队|偷偷摸摸")) continue;
                    var pm = ProvinceRegex.Match(fn);
                    if (pm.Success)
                    {
                        string prov = NormalizeProvince(pm.Value);
                        if (!activeProvs.Contains(prov)) continue;
                    }
                    allCandidates.Add(w);
                }
            }
            if (allCandidates.Count == 0) return null;
            string pick;
            lock (_spokenFilesLock)
            {
                var fresh = allCandidates.Where(w => !_sessionSpokenFiles.Contains(w)).ToArray();
                var pool = fresh.Length > 0 ? fresh : allCandidates.ToArray();
                pick = pool[_rng.Next(pool.Length)];
                _sessionSpokenFiles.Add(pick);
            }
            RememberSpoken(pick);
            return pick;
        }

        private static int _coldTalkGapSec = 65;

        public static string CheckColdTalk(DateTime now)
        {
            if (!_cfg.SpeakEnabled || (now - _lastColdTalkAt).TotalSeconds < _coldTalkGapSec) return null;
            bool roomHasPeople = !ActiveViewers.IsEmpty || _rankBoard.Count > 0 || _playerTeams.Count > 0 || _observedDonorRanks.Count > 0;
            if (!roomHasPeople) return null;
            if ((now - _lastUserInteractionAt).TotalSeconds < 18) return null;
            if (!DirectReplies.IsEmpty || !VisitorWelcomes.IsEmpty || !SupporterWelcomes.IsEmpty) return null;
            if (Volatile.Read(ref _pendingGiftSpeech) != null || _speechActive) return null;
            _lastColdTalkAt = now;
            _coldTalkGapSec = NextRand(90, 141);
            string coldWav = PickWarmupWav();
            if (string.IsNullOrEmpty(coldWav)) return null;
            AppendLog("[🎤 暖场防冷场] " + System.IO.Path.GetFileNameWithoutExtension(coldWav), "#64D2FF");
            EnqueueSpeech(new SpeechTask { UseWav = true, WavDir = System.IO.Path.GetDirectoryName(coldWav), ExactWavPath = coldWav }, 0);
            return coldWav;
        }

        private static string PickExistingSceneDir(string massiveSub, string voice2FallbackSub)
        {
            string mDir = System.IO.Path.Combine(MassiveVoice2Root, massiveSub);
            if (Directory.Exists(mDir) && Directory.GetFiles(mDir, "*.wav").Length > 0) return mDir;
            string vDir = System.IO.Path.Combine(Voice2Root, voice2FallbackSub);
            if (Directory.Exists(vDir) && Directory.GetFiles(vDir, "*.wav").Length > 0) return vDir;
            return System.IO.Path.Combine(Voice2Root, "01_日常回复");
        }

        private static string PickCategoryWav(string categoryOrDir, string keyword = null)
        {
            try
            {
                string dir = System.IO.Path.IsPathRooted(categoryOrDir)
                    ? categoryOrDir
                    : System.IO.Path.Combine(Voice2Root, categoryOrDir);
                if (!Directory.Exists(dir) || Directory.GetFiles(dir, "*.wav").Length == 0)
                {
                    if (!System.IO.Path.IsPathRooted(categoryOrDir))
                    {
                        string mDir = System.IO.Path.Combine(MassiveVoice2Root, categoryOrDir);
                        if (Directory.Exists(mDir)) dir = mDir;
                    }
                }
                if (!Directory.Exists(dir)) return null;
                var wavs = Directory.GetFiles(dir, "*.wav");
                if (wavs.Length == 0) return null;
                HashSet<string> activeProvs;
                lock (_teamsLock)
                    activeProvs = new HashSet<string>(_playerTeams.Values.Where(v => !string.IsNullOrEmpty(v)), StringComparer.OrdinalIgnoreCase);
                var safeWavs = wavs.Where(w =>
                {
                    var pm = ProvinceRegex.Match(System.IO.Path.GetFileNameWithoutExtension(w));
                    return !pm.Success || activeProvs.Contains(NormalizeProvince(pm.Value));
                }).ToArray();
                if (safeWavs.Length > 0) wavs = safeWavs;
                if (!string.IsNullOrEmpty(keyword))
                {
                    var kwMatches = wavs.Where(w => System.IO.Path.GetFileNameWithoutExtension(w).IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                    if (kwMatches.Length > 0) wavs = kwMatches;
                    else if (dir.IndexOf("03_游戏礼物", StringComparison.OrdinalIgnoreCase) >= 0) return null;
                }
                else if (dir.IndexOf("03_游戏礼物", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return null;
                }
                // 全场不重复优先：整场直播尽量不重样，播完一轮再重置
                string pick;
                lock (_spokenFilesLock)
                {
                    var freshSession = wavs.Where(w => !_sessionSpokenFiles.Contains(w)).ToArray();
                    if (freshSession.Length == 0)
                    {
                        foreach (var w in wavs) _sessionSpokenFiles.Remove(w);
                        freshSession = wavs;
                    }
                    var fresh = freshSession.Where(w => !IsRecentlySpoken(w)).ToArray();
                    var pool = fresh.Length > 0 ? fresh : freshSession;
                    pick = pool[NextRand(pool.Length)];
                    _sessionSpokenFiles.Add(pick);
                }
                RememberSpoken(pick);
                return pick;
            }
            catch { return null; }
        }

        private static bool IsBlockedUnsafeChat(string chat)
        {
            if (string.IsNullOrWhiteSpace(chat)) return false;
            string norm = StripPunctuation(chat);
            if (Regex.IsMatch(norm, @"约吗|约一下|出来约|约炮|一起吃饭|单独吃饭|出来喝一杯|去酒店|开房|陪睡|包夜|卖吗|多少钱一晚|裸聊|加微信|加微|微信号|加个?[Vv]|联系方式|私聊|私信约"))
                return true;
            if (Regex.IsMatch(norm, @"杀人|杀过人|砍人|捅人|打死人|自杀|跳楼|轻生|吸毒|贩毒|毒品|冰毒|大麻|枪支|炸弹|爆炸物|赌博|博彩|六合彩|洗钱|诈骗|传销|刷单|兼职|办假证|色情|黄片|裸|胸|腿|骚|滚|傻逼|草你|操你|妈的|去死|好丑"))
                return true;
            return false;
        }

        private static string StripPunctuation(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return Regex.Replace(text, @"[\s\p{P}\p{S}]+", "").Trim();
        }

        private static string MatchSmartChatReply(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string norm = StripPunctuation(text);
            if (norm.Length == 0) return null;
            if (Regex.IsMatch(norm, @"女的(?:吗|呀|啊|吧)?$|男的(?:吗|呀|啊|吧)?$|是女的|是男的|女生(?:吗|呀|吧)?$|妹子(?:吗|呀|啊|吧)?$|小姐姐(?:吗|呀|啊|吧)?$|男的女的|女的还是男的|男的还是女的|帅哥还是美女|美女还是帅哥|男主播|女主播|性别"))
                return "我是小姐姐呀，声音听出来了吗？点个关注留下来陪我一起冲榜吧！";
            if (Regex.IsMatch(norm, @"叫什么名字|你叫什么|怎么称呼|你叫啥|主播名字"))
                return "叫我甜心助播就行啦！快来选你的家乡战队一起冲榜吧！";
            if (Regex.IsMatch(norm, @"多大|几岁|多少岁|年龄|哪年|年纪"))
                return "哈哈秘密哦，永远十八岁！你猜猜看，点个赞给你的省份加把油！";
            if (Regex.IsMatch(norm, @"哪儿的人|哪里人|哪里的|哪个省|老家哪|家在哪"))
                return "主播来自五湖四海老乡大家庭，不管你哪个省的，今天咱们都一起冲榜！";
            if (Regex.IsMatch(norm, @"结婚|有对象|男朋友|女朋友|单身|谈恋爱|处对象"))
                return "哈哈现在专心陪大家冲榜搞事业呢，先帮你的家乡冲进前三再说！";
            if (Regex.IsMatch(norm, @"是不是机器人|机器人吗|AI吗|AI|真人吗|是不是真人|录播"))
                return "我是真人呀！实时陪大家互动呢，你扣个省份名字试试，点个赞咱们一起冲！";
            if (Regex.IsMatch(norm, @"声音.*好听|好温柔|好好听|太好听了|露.*脸|摄像头"))
                return "谢谢夸奖呀！喜欢听就点个免费关注留下来，咱们一边唠嗑一边冲榜！";
            if (Regex.IsMatch(norm, @"吃了吗|吃了嘛|吃饭了没|吃饭了吗|吃饭了嘛|吃饭没|吃了没|吃过饭"))
                return "还没顾上吃呢老铁！一开播就忙着盯公屏陪大家冲榜，等打完这局再去整口热的！你吃过了没有呀，先点个赞给家乡加把油！";
            if (Regex.IsMatch(norm, @"累不累|辛苦|几点下播|嗓子|喝口水|休息|太拼"))
                return "有你们在公屏陪着聊天一点都不累！主播越聊越精神，只要大家玩得开心我就一直陪着，先把眼前这局冲进前三再说！";
            if (Regex.IsMatch(norm, @"怎么加群|加粉丝群|粉丝群|灯牌|进群"))
                return "点左上角头像旁边的粉丝团灯牌就是自家人啦，咱们在直播间天天见面！";
            if (Regex.IsMatch(norm, @"唱首歌|真好玩|好刺激|太有趣"))
                return "喜欢玩就点个免费关注留下来！咱们一边听歌一边给家乡冲榜！";
            return null;
        }

        private static string MatchProvinceGameReply(string text)
        {
            string norm = StripPunctuation(text);
            if (norm.Length == 0) return null;
            if (Regex.IsMatch(norm, @"(?:还没|没有|没|未|无法|不会|找不到).*(?:加入|选|进|上车|小手柄)"))
                return "点下方小手柄选你的省份，选好就能参加。免费点个赞也能给家乡搭把手。";
            var province = ProvinceRegex.Match(norm);
            if (province.Success && Regex.IsMatch(norm, @"排第几|第几名|第几|排名多少|排多少|进前十|进前三|进主榜"))
            {
                string name = NormalizeProvince(province.Value);
                var entry = _rankBoard.FirstOrDefault(item => item.Value.Province == name);
                return _currentRankSummary.Length != 0 && entry.Key > 0
                    ? string.Format("{0}现在排第{1}。", name, entry.Key)
                    : "这次画面还没确认" + name + "的名次。";
            }
            if (Regex.IsMatch(norm, @"换.*省|退出.*省|改.*省|改选.*省"))
                return "点开下方小手柄重新选一下想支持的省份就能切换战队啦！";
            if (Regex.IsMatch(norm, @"连击|怎么刷连击"))
                return "送礼物的时候别松手一直连点，就能刷出超帅的连击特效啦！";
            if (Regex.IsMatch(norm, @"怎么玩|咋玩|咋弄|怎么弄|怎么参与|怎么加入|怎么上车|怎么选省|如何加入|小手柄|怎么给家乡|免费票|点赞.*有用|关注.*加多少|冲进前三"))
                return "点下方小手柄选你的省份，选好就能参加。免费点个赞也能给家乡搭把手。";
            if (Regex.IsMatch(norm, @"苹果|安卓|加载中|卡在|卡不卡"))
                return "安卓和苹果手机都能玩的！如果加载慢点一下小手柄刷新，或者点赞先帮家乡加增幅！";
            if (Regex.IsMatch(norm, @"主榜|前几名|前十|候补|掉出"))
                return "只有积分前十的省份才能进主榜，十一到三十一名在候补蓄力，攒够分就能杀进前十！";
            if (Regex.IsMatch(norm, @"[赢嬴]了几把|下一把|下一局|几分钟|什么时候开|几点开"))
                return "这一局结束马上就开下一把！想看最新榜单和倒计时看屏幕上方的进度条就行！";
            if (Regex.IsMatch(norm, @"(?:积分|分数|票数|对面).*(?:自己涨|自动涨|为什么涨|这么快)|不(?:刷|送)礼物.*涨"))
                return "开局后积分会自己慢慢涨，礼物有额外效果。免费点赞也能帮你选的省份。";
            if (Regex.IsMatch(norm, @"偷家|偷塔|红.*绿.*区别|扣对面"))
                return "红仙女棒给自己加一万票，绿仙女棒专门扣对面一万一，偷家必备神器！";
            if (Regex.IsMatch(norm, @"红棒|红仙女棒") && Regex.IsMatch(norm, @"多少|几毛|几块|价格|什么用|干嘛|作用|有啥用|效果"))
                return "红色仙女棒只要一毛钱一根，就能给家乡直接加一万票，性价比超高！";
            if (Regex.IsMatch(norm, @"绿棒|绿仙女棒") && Regex.IsMatch(norm, @"什么用|干嘛|扣多少|多少"))
                return "绿色仙女棒给对手扣一万一千票。";
            if (Regex.IsMatch(norm, @"空投") && Regex.IsMatch(norm, @"多少|六百万|效果|加"))
                return ProvinceGiftRules["神秘空投"];
            if (Regex.IsMatch(norm, @"神龙|喷射") && Regex.IsMatch(norm, @"多少|最强|效果|加"))
                return ProvinceGiftRules["超能喷射"];
            string gift = FindProvinceGift(norm);
            if (gift != null && Regex.IsMatch(norm, @"多少|几秒|怎么用|干嘛|什么用|什么效果|效果|作用|没动|六百万|最强"))
                return ProvinceGiftRules[gift];
            if (Regex.IsMatch(norm, @"跑车|嘉年华|棒棒糖|小心心|玫瑰|大啤酒|最划算"))
                return "想帮家乡冲分推荐红绿仙女棒、魔法镜和神秘空投；当然跑车、嘉年华和小心心主播也全都收得到！";
            if (Regex.IsMatch(norm, @"谁第一|谁是第一|谁排第一|第一名.*谁|谁领先|谁领跑|榜首|第几名.*谁|第二名|垫底|最后一名|哪些省|榜一大哥"))
                return _lastTopProvince.Length > 0 ? _lastTopProvince + "现在领跑。" : "这次画面还没确认榜首。";
            return null;
        }

        private static readonly Regex PresenceEnding = new Regex(EntryNotice + "|" + ExitNotice, RegexOptions.Compiled);
        private static Dictionary<string, int> _presenceRows = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static List<string> _lastChatLines;

        private static bool TryReadPresenceNotice(string line, out string name, out bool leaving)
        {
            var match = ViewerExit.Match(line);
            leaving = match.Success;
            if (!leaving)
            {
                int sep = line.IndexOfAny(new[] { ':', '：' });
                if (sep > 0)
                {
                    string body = line.Substring(sep + 1).Trim();
                    if (!Regex.IsMatch(body, @"^(?:我)?(?:也)?(?:刚刚?)?(?:" + EntryNotice + @"|来了|joined)[！!。~呀啊]?$", RegexOptions.IgnoreCase))
                    {
                        name = "";
                        return false;
                    }
                }
                match = ViewerEntry.Match(line);
            }
            name = match.Success ? CleanViewerName(match.Groups["viewer"].Value, "") : "";
            return name.Any(char.IsLetterOrDigit);
        }

        private static IEnumerable<string> SplitCrowdedChatLines(List<string> lines)
        {
            foreach (string line in lines)
            {
                if (line.IndexOfAny(new[] { ':', '：' }) >= 0)
                {
                    yield return line;
                    continue;
                }
                var endings = PresenceEnding.Matches(line);
                if (endings.Count < 2)
                {
                    yield return line;
                    continue;
                }
                int cursor = 0;
                foreach (Match ending in endings)
                {
                    int end = ending.Index + ending.Length;
                    string notice = line.Substring(cursor, end - cursor).Trim(' ', '、', '，', '。', '！');
                    if (ViewerEntry.IsMatch(notice) || ViewerExit.IsMatch(notice)) yield return notice;
                    cursor = end;
                }
                if (cursor < line.Length) yield return line.Substring(cursor).Trim();
            }
        }

        private static readonly ConcurrentDictionary<string, DateTime> _lastEntryWelcomeAt =
            new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static bool ActivateViewer(string name)
        {
            var now = DateTime.UtcNow;
            DateTime prevAt;
            if (ActiveViewers.ContainsKey(name))
            {
                // 抖音公屏不会显示“离开直播间”，同一人超过 45 秒再次触发新进房行时允许重新欢迎
                if (_lastEntryWelcomeAt.TryGetValue(name, out prevAt) && (now - prevAt).TotalSeconds < 45)
                    return false;
            }
            long seq = Interlocked.Increment(ref _presenceSequence);
            ActiveViewers[name] = seq;
            _lastEntryWelcomeAt[name] = now;
            DepartedViewers.Remove(name);
            return true;
        }

        private static void MarkViewerDeparture(string name, bool baseline)
        {
            long previous;
            if (!DepartedViewers.Add(name)) return;
            ActiveViewers.TryRemove(name, out previous);
            string prefix = name + "|";
            foreach (var k in _chatMemoryLedger.Keys.Where(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
                _chatMemoryLedger.Remove(k);
            if (baseline) return;
            _statDepartures++;
            string notice = "[观众离房] " + name;
            SetMsgUi(notice, "#64D2FF");
            AppendLog(notice, "#64D2FF");
            UpdateStatsText();
        }

        private sealed class ChatMemoryEntry
        {
            public DateTime SpokenAtLocal;
            public long PresenceSeq;
        }
        private static readonly Dictionary<string, ChatMemoryEntry> _chatMemoryLedger =
            new Dictionary<string, ChatMemoryEntry>(StringComparer.OrdinalIgnoreCase);

        private static string BuildChatMemoryKey(string line, out string viewer, out long presenceSeq)
        {
            string cleaned = Regex.Replace(line, @"^\s*[\[【(]?\d{1,2}[:：]\d{2}(?:[:：]\d{2})?[\]】)]?\s*", "");
            int sep = cleaned.IndexOfAny(new[] { ':', '：' });
            viewer = sep > 0 ? CleanViewerName(cleaned.Substring(0, sep), "") : "";
            string normBody = StripPunctuation(sep > 0 ? cleaned.Substring(sep + 1) : cleaned);
            presenceSeq = 0;
            if (viewer.Length > 0) ActiveViewers.TryGetValue(viewer, out presenceSeq);
            return viewer + "|" + normBody;
        }

        private static void ProcessChatFrame(List<string> lines, bool baseline)
        {
            var nextPresenceRows = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var visibleExits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var visibleArrivals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var knownArrivals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var arrivalCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var visible = SplitCrowdedChatLines(lines.Select(NormalizeOcrText).ToList())
                .Where(line => !IsSelfUiLine(line)).ToList();
            int firstReply = baseline ? visible.FindLastIndex(IsExplicitViewerInteraction) : -1;
            var visibleChatRows = new Dictionary<string, int>();
            for (int index = 0; index < visible.Count; index++)
            {
                string name;
                bool leaving;
                if (!TryReadPresenceNotice(visible[index], out name, out leaving)) continue;
                if (leaving)
                {
                    visibleExits[name] = index;
                    continue;
                }
                visibleArrivals[name] = index;
                int count, previous;
                arrivalCounts.TryGetValue(name, out count);
                arrivalCounts[name] = ++count;
                if (_presenceRows.TryGetValue("in:" + name, out previous) && previous >= count)
                    knownArrivals[name] = index;
            }

            for (int index = 0; index < visible.Count; index++)
            {
                string line = visible[index];
                string name;
                bool leaving;
                if (TryReadPresenceNotice(line, out name, out leaving))
                {
                    string key = (leaving ? "out:" : "in:") + name;
                    int count, previous, exitIndex;
                    nextPresenceRows.TryGetValue(key, out count);
                    nextPresenceRows[key] = ++count;
                    int arrivalIndex;
                    bool afterExit = !leaving && DepartedViewers.Contains(name)
                        && visibleExits.TryGetValue(name, out exitIndex) && exitIndex < index;
                    bool afterArrival = leaving && ActiveViewers.ContainsKey(name)
                        && visibleArrivals.TryGetValue(name, out arrivalIndex) && arrivalIndex < index;
                    if (!afterExit && !afterArrival && _presenceRows.TryGetValue(key, out previous) && previous >= count)
                        continue;
                    if (leaving)
                    {
                        int laterArrival;
                        // OCR sometimes restores an old exit above a newer arrival that is still visible.
                        if (!knownArrivals.TryGetValue(name, out laterArrival) || laterArrival < index)
                            MarkViewerDeparture(name, baseline);
                    }
                    else if (!visibleExits.TryGetValue(name, out exitIndex) || exitIndex < index)
                    {
                        if (baseline) ActivateViewer(name);
                        else HandleChatLine(line);
                    }
                    continue;
                }

                var join = GameJoin.Match(line);
                if (join.Success)
                {
                    name = CleanViewerName(join.Groups["viewer"].Value, "老铁");
                    string key = "join:" + name + ":" + NormalizeProvince(join.Groups["province"].Value);
                    int count, previous, exitIndex;
                    nextPresenceRows.TryGetValue(key, out count);
                    nextPresenceRows[key] = ++count;
                if ((baseline && index != firstReply) || (_presenceRows.TryGetValue(key, out previous) && previous >= count)
                    || (visibleExits.TryGetValue(name, out exitIndex) && exitIndex > index))
                {
                    if (baseline && join.Groups["viewer"].Success)
                    {
                        string p = NormalizeProvince(join.Groups["province"].Value);
                        lock (_teamsLock) _playerTeams[name] = p;
                        _viewerMemory.RememberTeam(name, p, DateTime.Now);
                    }
                    continue;
                }
                    HandleChatLine(line);
                    continue;
                }

                SortedDictionary<int, ProvinceStanding> rankRow;
                if (IsTimerOcrLine(line) || GiftNotice.IsMatch(line) || TryReadRankRow(line, out rankRow)) continue;
                string rowKey = StripPunctuation(line);
                if (rowKey.Length == 0) continue;
                int countNow, previousCount;
                visibleChatRows.TryGetValue(rowKey, out countNow);
                visibleChatRows[rowKey] = ++countNow;
                if (_previousChatRows.TryGetValue(rowKey, out previousCount) && countNow <= previousCount) continue;
                string viewerName;
                long presenceSeq;
                string ledgerKey = BuildChatMemoryKey(line, out viewerName, out presenceSeq);
                ChatMemoryEntry prevMem;
                if (!baseline && _chatMemoryLedger.TryGetValue(ledgerKey, out prevMem))
                {
                    double elapsedSec = (DateTime.Now - prevMem.SpokenAtLocal).TotalSeconds;
                    bool sameStay = viewerName.Length > 0 ? (prevMem.PresenceSeq == presenceSeq && elapsedSec < 600) : (elapsedSec < 180);
                    if (sameStay && countNow <= 1) continue;
                }
                if (_chatMemoryLedger.Count > 400)
                {
                    foreach (var oldK in _chatMemoryLedger.Where(kv => (DateTime.Now - kv.Value.SpokenAtLocal).TotalMinutes > 15).Select(kv => kv.Key).ToList())
                        _chatMemoryLedger.Remove(oldK);
                }
                _chatMemoryLedger[ledgerKey] = new ChatMemoryEntry { SpokenAtLocal = DateTime.Now, PresenceSeq = presenceSeq };
                if (!baseline || index == firstReply) HandleChatLine(line);
            }
            _presenceRows = nextPresenceRows;
            _previousChatRows = visibleChatRows;
        }

        private static void ScanTick(object sender, EventArgs e)
        {
            if (!_isRunning || Interlocked.CompareExchange(ref _scanBusy, 1, 0) != 0) return;
            int version = _scanVersion;
            var tRect = _cfg.TimerRect != null ? _cfg.TimerRect.ToRect() : System.Drawing.Rectangle.Empty;
            var rRect = _cfg.RankRect != null ? _cfg.RankRect.ToRect() : System.Drawing.Rectangle.Empty;
            var gRect = _cfg.GiftRect != null ? _cfg.GiftRect.ToRect() : System.Drawing.Rectangle.Empty;
            var cRect = _cfg.ChatRect != null ? _cfg.ChatRect.ToRect() : System.Drawing.Rectangle.Empty;

            Task.Run(() =>
            {
                try
                {
                    var capturedAt = DateTime.UtcNow;
                    bool directFeedActive = (capturedAt - _lastDirectFeedUtc).TotalMinutes < 5;
                    List<string> tLines, gLines, cLines, rLines;
                    using (var timer = CaptureScreenRegion(tRect))
                    using (var chat = directFeedActive ? null : CaptureScreenRegion(cRect))
                    using (var gift = (directFeedActive || gRect == cRect) ? null : CaptureScreenRegion(gRect))
                    using (var rank = CaptureScreenRegion(rRect == cRect ? System.Drawing.Rectangle.Empty : rRect))
                    {
                        gLines = directFeedActive ? null : GiftFrames.Read(gift);
                        cLines = directFeedActive ? null : ChatFrames.Read(chat);
                        tLines = TimerFrames.Read(timer);
                        rLines = rank != null ? RankFrames.Read(rank) : ((gLines != null && gLines.Count > 0) ? gLines : cLines);
                        if (!directFeedActive && gRect == cRect) gLines = cLines;
                    }


                    _mainWin.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            if (!_isRunning || version != _scanVersion) return;
                            Volatile.Write(ref _publishingScan, 1);
                            if (tLines != null) ProcessTimerLines(tLines, true);
                            else if (cLines != null) ProcessTimerLines(cLines, false);
                            if (cLines != null && !object.ReferenceEquals(_lastChatLines, cLines))
                            {
                                ProcessChatFrame(cLines, _lastChatLines == null);
                                _lastChatLines = cLines;
                            }
                            UpdateProvinceRankings(rLines, capturedAt);
                            if (cLines != null || gLines != null)
                            {
                                if (!object.ReferenceEquals(cLines, _lastGiftChatLines) || !object.ReferenceEquals(gLines, _lastGiftLines))
                                {
                                    ProcessGiftFrame(cLines, gLines, capturedAt, !_giftBaselineReady);
                                    _giftBaselineReady = true;
                                    _lastGiftChatLines = cLines;
                                    _lastGiftLines = gLines;
                                }
                                else CommentOnGift(capturedAt);
                            }
                            CheckColdTalk(capturedAt);
                            CheckRandomTimeShoutout(capturedAt);
                        }
                        catch (Exception ex) { AppendLog("识别异常: " + ex.Message, "#FF453A"); }
                        finally
                        {
                            Volatile.Write(ref _publishingScan, 0);
                            Interlocked.Exchange(ref _scanBusy, 0);
                        }
                    }));
                }
                catch (Exception ex)
                {
                    Interlocked.Exchange(ref _scanBusy, 0);
                    _mainWin.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_isRunning && version == _scanVersion)
                            AppendLog("识屏异常: " + ex.Message, "#FF453A");
                    }));
                }
            });
        }

        private static string MatchKeywordReply(string line)
        {
            if (string.IsNullOrEmpty(_cfg.KeywordRules) || string.IsNullOrWhiteSpace(line)) return null;
            // 防止画面按钮“礼物/关注/时间”反复误触发，且长问句留给 DeepSeek 精准作答；无论有无问号均按统一语义识别
            string normLine = StripPunctuation(line);
            if (normLine.Length == 0) return null;
            if (!Regex.IsMatch(line, @"[？?]|[:：]") && !Regex.IsMatch(normLine, @"怎么|咋|多少|啥|什么|哪|几|谁|为什么|为啥|是不是|能不能|有没有|^(?:.*)(?:吗|嘛|么|呢|没)$")) return null;
            if (normLine.Length > 7 && !string.IsNullOrEmpty(_cfg.LlmApiKey)) return null;
            foreach (var rawRule in _cfg.KeywordRules.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int sep = rawRule.IndexOf("=>");
                if (sep <= 0) continue;
                string keysPart = rawRule.Substring(0, sep).Trim();
                string ansPart = rawRule.Substring(sep + 2).Trim();
                if (string.IsNullOrEmpty(keysPart) || string.IsNullOrEmpty(ansPart)) continue;
                foreach (var kw in keysPart.Split('|'))
                {
                    string k = kw.Trim();
                    if (k.Length > 0 && line.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return ansPart;
                }
            }
            return null;
        }

        private static void HandleChatLine(string line)
        {
            line = NormalizeOcrText(line);
            if (Regex.IsMatch(line, "^(说点什么|发送|系统提示|欢迎来到直播间|礼物飘屏)") || Regex.IsMatch(line, @"分享了直播间$")) return;
            string tag = "[💬 弹幕提词]", hex = "#30D158", suggest = "提词：" + line, speak = null, fallbackSpeak = null, wavDir = null;
            int priority = 0;
            bool excited = false;
            string welcomeName = null;

            var gameJoin = GameJoin.Match(line);
            string presenceName;
            bool presenceLeaving;
            bool isViewerEntry = TryReadPresenceNotice(line, out presenceName, out presenceLeaving) && !presenceLeaving;
            var viewerEntry = isViewerEntry ? ViewerEntry.Match(line) : Match.Empty;
            int separator = line.IndexOfAny(new[] { ':', '：' });
            string chat = separator > 0 ? line.Substring(separator + 1).Trim() : line.Trim();

            var compoundJoinPlay = Regex.Match(line, @"^(?:(?<viewer>[^:：]{1,40}?)\s*[:：]\s*)?(?!.*(?:还没|没有|没|未)).*(?:加入|进了)\s*(?<province>" + ProvinceRegex + @")(?:省|市|区)?(?:队|阵营)?.*(?:怎么玩|咋玩|咋弄|怎么弄)");
            if (compoundJoinPlay.Success)
            {
                _lastUserInteractionAt = DateTime.UtcNow;
                string province = NormalizeProvince(compoundJoinPlay.Groups["province"].Value);
                string name = CleanViewerName(compoundJoinPlay.Groups["viewer"].Value, "老铁");
                var now = DateTime.UtcNow;
                _playerTeams[name] = province;
                _viewerMemory.RememberTeam(name, province, DateTime.Now);
                _teamActivity[province] = now;
                RecordGameActivity(now);
                tag = "[加入阵营]"; hex = "#FFD60A"; priority = 1; wavDir = System.IO.Path.Combine(Voice2Root, "04_进房欢迎");
                var current = _rankBoard.FirstOrDefault(item => item.Value.Province == province);
                fallbackSpeak = string.Format("老铁来{0}这边啦，欢迎。", province);
                speak = GetJoinWelcome(name, province, _currentRankSummary.Length > 0 ? current.Key : 0, _joinWelcomeStyle++)
                    + " 点下方小手柄选好后，免费点赞也能给家乡搭把手！";
                suggest = speak;
            }
            else if (gameJoin.Success)
            {
                _lastUserInteractionAt = DateTime.UtcNow;
                string name = CleanViewerName(gameJoin.Groups["viewer"].Value, "老铁");
                string province = NormalizeProvince(gameJoin.Groups["province"].Value);
                string existingTeam;
                if (gameJoin.Groups["viewer"].Success && _playerTeams.TryGetValue(name, out existingTeam) && existingTeam == province)
                {
                    DateTime lastJoinAt;
                    lock (_cooldownLock)
                    {
                        if (_welcomeCooldown.TryGetValue("join:" + name + ":" + province, out lastJoinAt) && (DateTime.UtcNow - lastJoinAt).TotalSeconds < 10)
                            return;
                    }
                }
                lock (_cooldownLock) { _welcomeCooldown["join:" + name + ":" + province] = DateTime.UtcNow; }
                var now = DateTime.UtcNow;
                bool arrived = ActivateViewer(name);
                if (arrived) _viewerMemory.Visit(name, now);
                CheckViewerMemory();
                _playerTeams[name] = province;
                _viewerMemory.RememberTeam(name, province, DateTime.Now);
                _teamActivity[province] = now;
                RecordGameActivity(now);
                tag = "[加入阵营]"; hex = "#FFD60A"; priority = 1; wavDir = System.IO.Path.Combine(Voice2Root, "04_进房欢迎");
                suggest = name + "加入了" + province;
                var current = _rankBoard.FirstOrDefault(item => item.Value.Province == province);
                fallbackSpeak = string.Format("老铁来{0}这边啦，欢迎。", province);
                speak = GetJoinWelcome(name, province, _currentRankSummary.Length > 0 ? current.Key : 0, _joinWelcomeStyle++);
                suggest = speak;
            }
            else if (Regex.IsMatch(line, @"关注了主播|关注了你|关注了|followed") && !Regex.IsMatch(line, @"(?:怎么|如何|为什么|有用|加多少|吗|呢|[？?])"))
            {
                string fname = CleanViewerName(Regex.Replace(line, @"(?:[:：]?\s*)?(?:关注了主播|关注了你|关注了|followed).*", ""), "老铁");
                lock (_cooldownLock)
                {
                    DateTime lastF;
                    if (_welcomeCooldown.TryGetValue("follow:" + fname, out lastF) && (DateTime.UtcNow - lastF).TotalSeconds < 15) return;
                    _welcomeCooldown["follow:" + fname] = DateTime.UtcNow;
                }
                tag = "[❤️ 感谢关注]"; hex = "#FF375F"; priority = 1;
                wavDir = GetActiveCloneSlot() == "VOICE_CLONE_MODEL_1"
                    ? WelcomeDir
                    : System.IO.Path.Combine(Voice2Root, "04_进房欢迎");
                speak = _cfg.FollowTpl.Replace("{name}", fname);
                suggest = "❤️ " + speak;
            }
            else if (Regex.IsMatch(line, @"(?:点赞|点了个?赞|点亮了?红心|双击了?屏幕)了?(?:直播间)?[！!。]?\s*$") &&
                     !Regex.IsMatch(line, @"(?:怎么|如何|为什么|有用|加多少|吗|呢|[？?])"))
            {
                string rawLiker = Regex.Replace(line, @"(?:[:：]?\s*)?(?:为?主播|给?主播)?(?:点赞|点了个?赞|点亮了?红心|双击了?屏幕)了?(?:直播间)?[！!。]?\s*$", "").Trim();
                string lname = CleanViewerName(rawLiker, "老铁");
                lock (_cooldownLock)
                {
                    DateTime lastLike;
                    if (_welcomeCooldown.TryGetValue("like:" + lname, out lastLike) && (DateTime.UtcNow - lastLike).TotalSeconds < 45) return;
                    _welcomeCooldown["like:" + lname] = DateTime.UtcNow;
                }
                _lastUserInteractionAt = DateTime.UtcNow;
                RecordGameActivity(DateTime.UtcNow);
                bool isFemale;
                string title = FormatHonorific(lname, out isFemale);
                var prof = _viewerMemory.Find(lname);
                string province;
                if (!_playerTeams.TryGetValue(lname, out province) || string.IsNullOrEmpty(province))
                    province = prof.LastProvince;
                string joinTimeStr = prof.FirstSeenLocal != DateTime.MinValue ? prof.FirstSeenLocal.ToString("HH:mm:ss") : "刚进";
                tag = string.IsNullOrEmpty(province)
                    ? string.Format("[👍 感谢点赞·{0}]", joinTimeStr)
                    : string.Format("[👍 感谢点赞·{0}·{1}]", province, joinTimeStr);
                hex = "#FF9F0A"; priority = 1; wavDir = PickExistingSceneDir("02_妹妹和大哥大姐聊天", "01_日常回复");
                if (!string.IsNullOrEmpty(province))
                {
                    speak = isFemale
                        ? string.Format("感谢{0}点赞支持！{1}战队又涨票啦，姐妹们一起把赞点起来！", title, province)
                        : string.Format("感谢我{0}点赞支持！{1}战队又涨票啦，兄弟们一起把赞点起来！", title, province);
                }
                else
                {
                    speak = isFemale
                        ? string.Format("感谢{0}点赞助力！点下方小手柄选好省队，点赞就能给家乡涨票哦！", title)
                        : string.Format("感谢我{0}点赞助力！点下方小手柄选好省队，点赞就能给家乡涨票哦！", title);
                }
                suggest = "👍 " + speak;
            }
            else if (viewerEntry.Success)
            {
                string viewer = viewerEntry.Groups["viewer"].Value;
                string name = CleanViewerName(viewer, "");
                if (name.Length == 0) return;
                var lm = Regex.Match(viewer, @"^\s*(?:(?:Lv\.?|V|VIP|等级)\s*(\d{1,3})|(\d{1,3})\s*级)", RegexOptions.IgnoreCase);
                int level = lm.Success ? int.Parse(lm.Groups[1].Success ? lm.Groups[1].Value : lm.Groups[2].Value) : 0;
                if (!ActivateViewer(name)) return;
                _statGuests++;
                tag = "[观众进房]"; hex = "#64D2FF"; wavDir = System.IO.Path.Combine(Voice2Root, "04_进房欢迎");
                suggest = name + "进房了";
                var now = DateTime.UtcNow;
                welcomeName = name;
                var profile = _viewerMemory.Visit(name, now);
                CheckViewerMemory();
                if (level >= _cfg.VipMinLevel)
                {
                    _statVips++;
                    tag = string.Format("[👑 {0}级神豪进房]", level); hex = "#FFD60A";
                    priority = 2; excited = true;
                    string[] vipLines = new[]
                    {
                        string.Format("全体起立！！热烈欢迎{0}级神豪{1}大哥驾到！！有大哥坐镇，今天排面直接拉满！", level, name),
                        string.Format("哇塞！！{0}级超级大佬{1}来啦！！欢迎大哥回家，今天必须把榜一抬起来！", level, name),
                        string.Format("重磅贵宾！！欢迎{0}级{1}大哥莅临直播间！兄弟们把欢迎大哥打在公屏上！", level, name)
                    };
                    speak = vipLines[new Random().Next(vipLines.Length)];
                    suggest = "👑 " + speak;
                }
                else
                {
                    excited = !_playerTeams.ContainsKey(name) && TrySupporterWelcome(name, profile, now, out speak);
                    if (excited)
                    {
                        tag = "[老朋友回访]"; hex = "#FFD60A"; priority = 1;
                        suggest = speak;
                    }
                    else if (!_playerTeams.ContainsKey(name) && (_observedDonorPoints.ContainsKey(name) || _observedDonorRanks.Values.Contains(name)))
                    {
                        bool isF;
                        string title = FormatHonorific(name, out isF);
                        excited = true;
                        tag = "[👑 榜上老朋友回访]"; hex = "#FFD60A"; priority = 1;
                        speak = isF
                            ? string.Format("感谢我{0}！欢迎咱们榜上的{0}回来啦，有姐姐在今天排面拉满！", title)
                            : string.Format("感谢我{0}！欢迎咱们榜上的{0}回来啦，有{0}在今天必须起飞！", title);
                        suggest = speak;
                    }
                    else if (!_playerTeams.ContainsKey(name) && !string.IsNullOrEmpty(profile.LastGift))
                    {
                        speak = SmartGuestGreeting(name, out fallbackSpeak);
                        suggest = speak;
                    }
                    else if (!_playerTeams.ContainsKey(name))
                    {
                        speak = SmartGuestGreeting(name, out fallbackSpeak);
                        suggest = speak;
                    }
                }
                if (!string.IsNullOrEmpty(profile.LastChatText) && profile.LastChatLocal != DateTime.MinValue)
                {
                    string memHint = string.Format("[🧠 记忆唤醒] {0} 上次 {1:HH:mm:ss} 说过「{2}」", name, profile.LastChatLocal, profile.LastChatText);
                    AppendLog(memHint, "#64D2FF");
                    suggest = suggest + string.Format("（上次 {0:HH:mm} 聊过：{1}）", profile.LastChatLocal, profile.LastChatText);
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(chat)) return;
                // 自动屏蔽低俗、约饭约见、引流及暴力违法等平台红线弹幕，直接静默忽略
                if (IsSelfUiLine(StripPunctuation(line))) return;
                if (IsBlockedUnsafeChat(chat)) return;

                // 主动打招呼（你好/哈喽/在吗，兼容 主播/小姐姐 前缀或后缀）与加油助威优先回应
                if (IsGreetingChat(StripPunctuation(chat)))
                {
                    tag = "[👋 热情招呼]"; hex = "#30D158"; wavDir = System.IO.Path.Combine(Voice2Root, "04_进房欢迎");
                    speak = "欢迎新朋友来到直播间！";
                    suggest = speak; priority = 1;
                }
                else if (Regex.IsMatch(chat, @"加油|冲啊|冲冲冲|必胜|666|牛逼|太强了|给力") && (DateTime.Now - _lastAiReplyTime).TotalSeconds >= 10)
                {
                    _lastAiReplyTime = DateTime.Now;
                    string cheerWav = PickCategoryWav("01_日常回复");
                    if (!string.IsNullOrEmpty(cheerWav))
                    {
                        AppendLog("[🔥 配合助威] " + line, "#30D158");
                        if (_cfg.SpeakEnabled) EnqueueSpeech(new SpeechTask { UseWav = true, WavDir = System.IO.Path.Combine(Voice2Root, "01_日常回复") }, 0);
                        return;
                    }
                }
                else
                {
                    string kwReply = MatchProvinceGameReply(chat) ?? MatchSmartChatReply(chat) ?? MatchKeywordReply(chat);
                    if (kwReply != null)
                    {
                        if (kwReply == _lastDirectAnswerText && (DateTime.UtcNow - _lastDirectAnswerAt).TotalSeconds < 20) return;
                        _lastDirectAnswerText = kwReply;
                        _lastDirectAnswerAt = DateTime.UtcNow;
                        _lastUserInteractionAt = DateTime.UtcNow;
                        tag = "[💡 智能答疑]";
                        hex = "#64D2FF";
                        speak = kwReply;
                        suggest = "💡 智能答疑：" + kwReply;
                        priority = 1;
                    }
                    else
                    {
                        string pure = StripPunctuation(chat);
                        if (pure.Length < 2 || Regex.IsMatch(pure, @"^\d+$") || IsSelfUiLine(line)) return;
                        if (Regex.IsMatch(line, @"[\{\}\[\]<>\\]|http|127\.0\.0\.1|8769|/feed/|directFeed|topProvince|llmCalls|guests|直推")) return;
                        if (separator < 0 && !Regex.IsMatch(pure, @"[\u4e00-\u9fff]{3,}")) return;
                        if ((DateTime.Now - _lastAiReplyTime).TotalSeconds < 12) return;
                        if (!string.IsNullOrEmpty(_cfg.LlmApiKey) && Interlocked.CompareExchange(ref _llmInFlight, 1, 0) == 0)
                        {
                            _lastAiReplyTime = DateTime.Now;
                            string chatCopy = chat;
                            Task.Run(() =>
                            {
                                try
                                {
                                    string aiReply = FetchLlmReply(chatCopy);
                                    if (string.IsNullOrWhiteSpace(aiReply) || aiReply.IndexOf("SKIP", StringComparison.OrdinalIgnoreCase) >= 0) return;
                                    if (IsRecentlySpoken(aiReply)) return;
                                    RememberSpoken(aiReply);
                                    AppendLog("[🧠 DeepSeek快答] " + chatCopy + " -> " + aiReply, "#64D2FF");
                                    SetMsgUi("[🧠 DeepSeek快答] " + chatCopy, "#64D2FF");
                                    SetSuggestUi("🧠 DeepSeek：" + aiReply);
                                    if (_cfg.SpeakEnabled) EnqueueSpeech(new SpeechTask { SpeakText = aiReply, DirectReply = true, ExpiresAtUtc = DateTime.UtcNow.AddSeconds(35) }, 1);
                                }
                                finally { Interlocked.Exchange(ref _llmInFlight, 0); }
                            });
                        }
                    }
                }
            }

            if (separator > 0 && !viewerEntry.Success && !string.IsNullOrWhiteSpace(chat) && !string.IsNullOrEmpty(speak))
            {
                string chatViewer = CleanViewerName(line.Substring(0, separator), "");
                if (chatViewer.Length > 0) _viewerMemory.RememberChat(chatViewer, chat, speak, DateTime.Now);
            }
            UpdateStatsText();
            SetMsgUi(tag + " " + line, hex);
            SetSuggestUi(suggest);
            AppendLog(tag + " " + line, hex);
            if (_cfg.SpeakEnabled && !string.IsNullOrEmpty(speak))
            {
                bool isDirect = gameJoin.Success || compoundJoinPlay.Success || tag.StartsWith("[👍 感谢点赞") || tag == "[💡 智能答疑]" || tag == "[👋 热情招呼]";
                var task = new SpeechTask { DirectReply = isDirect, UseWav = wavDir != null, WavDir = wavDir, SpeakText = speak, FallbackSpeakText = fallbackSpeak, Excited = excited, ExpiresAtUtc = isDirect ? DateTime.UtcNow.AddSeconds(35) : DateTime.MinValue };
                if (welcomeName == null) EnqueueSpeech(task, priority);
                else EnqueueWelcome(welcomeName, task);
            }
        }

        private static void StartMicMonitor()
        {
            var t = new Thread(() =>
            {
                while (!_stopWorker)
                {
                    try
                    {
                        if (_cfg.MicDucking && _cfg.SpeakEnabled)
                        {
                            int peak = NativeWin32.SampleMicPeakOnce();
                            if (peak > 1400) _lastMicTalkTime = DateTime.Now;
                        }
                    }
                    catch { }
                    Thread.Sleep(180);
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private static bool TryEnqueueEdgeSpeech(string text, VoiceEntry voice, bool excited)
        {
            if (voice == null || voice.Engine != "edge") return false;
            if (!_cfg.MonitorOn && !(_cfg.LiveDevId >= 0 && _cfg.LiveDevId != _cfg.MonitorDevId)) return false;
            _edgeQueue.Enqueue(new EdgeSpeech { Text = text, Voice = voice.VoiceKey, Excited = excited });
            AppendLog("[🔊 音色路由] Edge · " + voice.Label, "#64D2FF");
            return true;
        }

        private static byte[] SynthesizeLocalWav(Windows.Media.SpeechSynthesis.SpeechSynthesizer synth, string text, VoiceEntry voice, bool excited)
        {
            if (voice == null || _localVoices.Count == 0) return null;
            int localIndex = voice.Engine == "local" ? voice.LocalIdx : Math.Min(1, Math.Max(0, _localVoices.Count - 1));
            synth.Voice = _localVoices[Math.Max(0, Math.Min(localIndex, _localVoices.Count - 1))];
            if (Windows.Foundation.Metadata.ApiInformation.IsPropertyPresent(
                "Windows.Media.SpeechSynthesis.SpeechSynthesizerOptions", "AudioPitch"))
            {
                try
                {
                    synth.Options.AudioPitch = excited ? 1.12 : 1.0;
                    synth.Options.SpeakingRate = excited ? 1.08 : 1.0;
                }
                catch (ArgumentException) { }
            }
            AppendLog("[🔊 音色路由] Windows 本地 · " + voice.Label, "#64D2FF");
            var stream = AwaitOp(synth.SynthesizeTextToStreamAsync(text));
            try
            {
                using (var reader = new DataReader(stream.GetInputStreamAt(0)))
                {
                    uint length = (uint)stream.Size;
                    AwaitOp(reader.LoadAsync(length));
                    byte[] buffer = new byte[length];
                    reader.ReadBytes(buffer);
                    return buffer;
                }
            }
            finally { stream.Dispose(); }
        }

        private static byte[] FetchSelectedCloneWav(string text, bool excited)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string modelId = GetActiveCloneModelId(excited);
            byte[] wav = null;
            if (!string.IsNullOrWhiteSpace(_cfg.FishApiKey) && !string.IsNullOrWhiteSpace(modelId))
                wav = FetchFishAudioWav(text, excited);
            if (wav == null) wav = FetchGptSovitsWav(text);
            return wav;
        }

        private static void StartSpeechWorker()
        {
            var t = new Thread(() =>
            {
                var synth = new Windows.Media.SpeechSynthesis.SpeechSynthesizer();
                while (!_stopWorker)
                {
                    // 主播正在说话时，机器人自动让路等待
                    if (_cfg.MicDucking && (DateTime.Now - _lastMicTalkTime).TotalSeconds < 1.5)
                    {
                        Thread.Sleep(150);
                        continue;
                    }
                    if (!_edgeQueue.IsEmpty || DateTime.UtcNow.Ticks < Interlocked.Read(ref _edgeBusyUntil))
                    {
                        Thread.Sleep(60);
                        continue;
                    }
                    SpeechTask task;
                    if (TryDequeuePriority(out task))
                    {
                        _speechActive = true;
                        Thread.Sleep(65);
                        try
                        {
                            // 动态问答与普通播报统一遵循界面当前音色；克隆链路保留精准问答与本地录音兜底。
                            if (task.DirectReply)
                            {
                                if (task.ExpiresAtUtc != DateTime.MinValue && DateTime.UtcNow > task.ExpiresAtUtc) continue;
                                var selectedVoice = GetSelectedVoice();
                                if (selectedVoice != null && selectedVoice.Engine == "edge")
                                {
                                    TryEnqueueEdgeSpeech(task.SpeakText, selectedVoice, task.Excited);
                                    continue;
                                }
                                if (selectedVoice != null && selectedVoice.Engine == "local")
                                {
                                    byte[] localAnswer = SynthesizeLocalWav(synth, task.SpeakText, selectedVoice, task.Excited);
                                    if (localAnswer != null) RouteWavBytes(localAnswer, 1.0f);
                                    continue;
                                }
                                AppendLog("[🔊 音色路由] 克隆 · " + (selectedVoice != null ? selectedVoice.Label : "默认声线"), "#BF5AF2");
                                byte[] answer = FetchSelectedCloneWav(task.SpeakText, task.Excited);
                                if (answer == null && !string.IsNullOrEmpty(task.FallbackSpeakText))
                                    answer = FetchSelectedCloneWav(task.FallbackSpeakText, task.Excited);
                                if (answer == null && GetActiveCloneSlot() != "VOICE_CLONE_MODEL_1")
                                {
                                    string qaDir = System.IO.Path.Combine(Voice2Root, "06_精准问答专属");
                                    string normSpk = StripPunctuation(task.SpeakText);
                                    if (Directory.Exists(qaDir) && normSpk.Length >= 4)
                                    {
                                        string prefix = normSpk.Substring(0, Math.Min(5, normSpk.Length));
                                        string qaHit = Directory.GetFiles(qaDir, "*.wav").FirstOrDefault(w => StripPunctuation(System.IO.Path.GetFileNameWithoutExtension(w)).Contains(prefix));
                                        if (!string.IsNullOrEmpty(qaHit))
                                        {
                                            AppendLog("[🔊 精准问答专属] " + System.IO.Path.GetFileNameWithoutExtension(qaHit), "#30D158");
                                            answer = File.ReadAllBytes(qaHit);
                                        }
                                    }
                                }
                                if (answer != null)
                                    RouteWavBytes(answer);
                                else if (task.UseWav && !string.IsNullOrEmpty(task.WavDir) && Directory.Exists(task.WavDir)
                                    && (GetActiveCloneSlot() == "VOICE_CLONE_MODEL_1"
                                        || (!task.WavDir.StartsWith(WelcomeDir, StringComparison.OrdinalIgnoreCase) && !task.WavDir.StartsWith(GiftDir, StringComparison.OrdinalIgnoreCase))))
                                {
                                    string localWav = PickCategoryWav(task.WavDir, task.WavKeyword);
                                    if (!string.IsNullOrEmpty(localWav))
                                    {
                                        AppendLog("[🔊 声线2女声替补] " + task.SpeakText, "#FF9F0A");
                                        RouteWavBytes(File.ReadAllBytes(localWav));
                                    }
                                    else
                                        AppendLog("[公屏克隆待补] " + task.SpeakText, "#FF9F0A");
                                }
                                else
                                    AppendLog("[公屏克隆待补] " + task.SpeakText, "#FF9F0A");
                                continue;
                            }
                            string activeSlot = GetActiveCloneSlot();
                            bool isVoice1 = activeSlot == "VOICE_CLONE_MODEL_1";
                            bool allowLocalCategoryWav = isVoice1
                                || (!string.IsNullOrEmpty(task.WavDir) && (task.WavDir.StartsWith(Voice2Root, StringComparison.OrdinalIgnoreCase) || task.WavDir.StartsWith(MassiveVoice2Root, StringComparison.OrdinalIgnoreCase)));
                            bool hasLocalWav = allowLocalCategoryWav && task.UseWav && !string.IsNullOrEmpty(task.WavDir) && Directory.Exists(task.WavDir) && Directory.GetFiles(task.WavDir, "*.wav").Length > 0;
                            bool spokeDynamic = false;

                            if (!string.IsNullOrEmpty(task.SpeakText))
                            {
                                var ve = GetSelectedVoice();
                                if (ve != null && ve.Engine == "edge")
                                {
                                    spokeDynamic = TryEnqueueEdgeSpeech(task.SpeakText, ve, task.Excited);
                                }
                                else if (ve != null && ve.Engine == "clone")
                                {
                                    AppendLog("[🔊 音色路由] 克隆 · " + ve.Label, "#BF5AF2");
                                    byte[] wav = FetchSelectedCloneWav(task.SpeakText, task.Excited);
                                    if (wav == null && !string.IsNullOrEmpty(task.FallbackSpeakText))
                                        wav = FetchSelectedCloneWav(task.FallbackSpeakText, task.Excited);
                                    if (wav != null)
                                    {
                                        RouteWavBytes(wav);
                                        spokeDynamic = true;
                                    }
                                    else if (hasLocalWav)
                                    {
                                        AppendLog("[🔊 真人声替补] 克隆接口暂不可达，播本地真人录音（绝不切机械音）", "#FF9F0A");
                                    }
                                    else
                                    {
                                        AppendLog("[⏭ 宁缺毋滥] 克隆接口暂不可达，跳过本次播报（绝不切机械音）", "#8E8E93");
                                    }
                                }
                                else if (ve != null && ve.Engine == "local")
                                {
                                    byte[] buf = SynthesizeLocalWav(synth, task.SpeakText, ve, task.Excited);
                                    if (buf != null)
                                    {
                                        RouteWavBytes(buf, 1.0f);
                                        spokeDynamic = true;
                                    }
                                }
                            }
                            if (!spokeDynamic && hasLocalWav)
                            {
                                if (!string.IsNullOrEmpty(task.ExactWavPath) && File.Exists(task.ExactWavPath))
                                {
                                    RouteWavBytes(File.ReadAllBytes(task.ExactWavPath));
                                }
                                else
                                {
                                    string pick = PickCategoryWav(task.WavDir, task.WavKeyword);
                                    if (!string.IsNullOrEmpty(pick))
                                        RouteWavBytes(File.ReadAllBytes(pick));
                                }
                            }
                            // 拟人化自然停顿：仅当使用 voice_2 声线时插入其专属笑声/咳嗽/喝水声，绝不跨声线串音
                            if (activeSlot == "VOICE_CLONE_MODEL_2" && ++_speechTurnCount % 20 == 0 && Directory.Exists(EmotionDir) && VisitorWelcomes.IsEmpty && SupporterWelcomes.IsEmpty && DirectReplies.IsEmpty && Volatile.Read(ref _pendingGiftSpeech) == null)
                            {
                                var ems = Directory.GetFiles(EmotionDir, "*.wav");
                                if (ems.Length > 0)
                                {
                                    Thread.Sleep(250);
                                    RouteWavBytes(File.ReadAllBytes(ems[NextRand(ems.Length)]), 1.25f);
                                }
                            }
                        }
                        catch (Exception ex) { AppendLog("[播报异常] " + ex.Message, "#FF453A"); }
                        finally { _speechActive = false; }
                    }
                    else Thread.Sleep(100);
                }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public static string ResolveChatReply(string rawLine, bool allowLlm, out string source)
        {
            source = "SKIP";
            if (string.IsNullOrWhiteSpace(rawLine)) return null;
            string line = NormalizeOcrText(rawLine).Trim();
            if (Regex.IsMatch(line, "^(说点什么|发送|系统提示|欢迎来到直播间|礼物飘屏)") || Regex.IsMatch(rawLine.Trim(), @"分享了直播间$")) return null;
            var gameJoin = GameJoin.Match(line);
            var compoundJoinPlay = Regex.Match(line, @"^(?:(?<viewer>[^:：]{1,40}?)\s*[:：]\s*)?(?!.*(?:还没|没有|没|未)).*(?:加入|进了)\s*(?<province>" + ProvinceRegex + @")(?:省|市|区)?(?:队|阵营)?.*(?:怎么玩|咋玩|咋弄|怎么弄)");
            if (compoundJoinPlay.Success)
            {
                string province = NormalizeProvince(compoundJoinPlay.Groups["province"].Value);
                string name = CleanViewerName(compoundJoinPlay.Groups["viewer"].Value, "老铁");
                source = "JOIN";
                var current = _rankBoard.FirstOrDefault(item => item.Value.Province == province);
                return GetJoinWelcome(name, province, _currentRankSummary.Length > 0 ? current.Key : 0, 0)
                    + " 点下方小手柄选好后，免费点赞也能给家乡搭把手！";
            }
            else if (gameJoin.Success)
            {
                string province = NormalizeProvince(gameJoin.Groups["province"].Value);
                string name = CleanViewerName(gameJoin.Groups["viewer"].Value, "老铁");
                source = "JOIN";
                var current = _rankBoard.FirstOrDefault(item => item.Value.Province == province);
                string joinLine = GetJoinWelcome(name, province, _currentRankSummary.Length > 0 ? current.Key : 0, 0);
                if (Regex.IsMatch(line, @"怎么玩|咋玩|咋弄|怎么弄"))
                    return joinLine + " 点下方小手柄选好后，免费点赞也能给家乡搭把手！";
                return joinLine;
            }
            int separator = line.IndexOfAny(new[] { ':', '：' });
            string chat = separator > 0 ? line.Substring(separator + 1).Trim() : line;
            if (string.IsNullOrWhiteSpace(chat)) return null;
            if (IsSelfUiLine(StripPunctuation(line))) return null;
            if (IsBlockedUnsafeChat(chat))
            {
                source = "BLOCK";
                return null;
            }
            if (IsGreetingChat(StripPunctuation(chat)))
            {
                source = "GREET";
                return "欢迎新朋友来到直播间！";
            }
            string kwReply = MatchProvinceGameReply(chat) ?? MatchSmartChatReply(chat) ?? MatchKeywordReply(chat);
            if (kwReply != null)
            {
                source = "RULE";
                return kwReply;
            }
            if (Regex.IsMatch(StripPunctuation(chat), @"加油|冲啊|冲冲冲|必胜|666|牛逼|太强了|给力"))
            {
                source = "CHEER";
                return "感谢兄弟们的助威！点赞扣起来，一起把家乡战队抬进前三！";
            }
            string pure = StripPunctuation(chat);
            if (allowLlm && pure.Length >= 2 && !Regex.IsMatch(pure, @"^\d+$") && !IsSelfUiLine(line) && !string.IsNullOrEmpty(_cfg.LlmApiKey))
            {
                string aiReply = FetchLlmReply(chat);
                if (!string.IsNullOrWhiteSpace(aiReply) && aiReply.IndexOf("SKIP", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    source = "DEEPSEEK";
                    return aiReply;
                }
            }
            return null;
        }

        public static bool EnsureClonedWav(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            _fishCooldownUntil = DateTime.MinValue;
            byte[] wav = FetchFishAudioWav(text, false);
            return wav != null && wav.Length > 44;
        }

        private static string FetchLlmReply(string userDanmaku)
        {
            try
            {
                var js = new JavaScriptSerializer();
                string sysPrompt = string.IsNullOrWhiteSpace(_cfg.LlmPersona)
                    ? "你是抖音【省份积分争霸赛】直播间的甜美女性助播。请用简短接地气的口语（25字以内）直接回答观众的问题。"
                    : _cfg.LlmPersona;
                sysPrompt += "\n规则：1.无论观众有没有打问号或标点，都要精准理解真实意思并直接回答（例如问是不是女的/几岁/怎么玩/礼物作用/方向常识，直接围绕原话回答）。2.像真人主播一样自然连贯聊两三句（45到85字左右，有情绪起伏和接梗，先直答核心再顺口互动），纯口语台词，不要输出任何括号动作或舞台提示。3.严禁胡乱编造“我站西藏”或复读“我是真人呀”；如果画面文字残缺或看不懂是不是观众聊天，一律输出 SKIP。4.只确认画面已提供的排名，不编造分数和局势。";
                sysPrompt += "\n先回答观众这句话。观众主动问礼物或充值时才讲对应规则。入队只欢迎该省队友，询问玩法先说小手柄选省，再说免费点赞。";
                sysPrompt += "\n【脑子与灵活性要求】1.根据当前北京时间(" + DateTime.Now.ToString("HH:mm") + ")、剩余倒计时与省榜战况自然接梗；2.不知道观众真实姓名时一律称呼“老铁/朋友/家人”，严禁自己瞎编“王哥/张总”等姓氏！";
                if (_lastTimerSec > 0) sysPrompt += "\n【本局剩余时间：" + (_lastTimerSec / 60) + "分" + (_lastTimerSec % 60) + "秒】";
                string rankSummary = _currentRankSummary;
                if (!string.IsNullOrEmpty(rankSummary)) sysPrompt += "\n【当前榜单：" + rankSummary + "】";
                lock (_recentGiftsLock)
                {
                    if (_recentGifts.Count > 0)
                    {
                        var lastG = _recentGifts[_recentGifts.Count - 1];
                        sysPrompt += string.Format("\n【最近礼物：{0}送了{1}】", lastG.Viewer, lastG.Gift);
                    }
                }
                var payload = new
                {
                    model = string.IsNullOrEmpty(_cfg.LlmModel) ? "deepseek-chat" : _cfg.LlmModel,
                    temperature = 0.45,
                    max_tokens = 150,
                    messages = new object[]
                    {
                        new { role = "system", content = sysPrompt },
                        new { role = "user", content = userDanmaku }
                    }
                };
                var req = new HttpRequestMessage(HttpMethod.Post, _cfg.LlmApiUrl);
                req.Headers.Add("Authorization", "Bearer " + _cfg.LlmApiKey);
                req.Content = new StringContent(js.Serialize(payload), Encoding.UTF8, "application/json");
                var resp = _directHttp.SendAsync(req).GetAwaiter().GetResult();
                if (!resp.IsSuccessStatusCode) return null;
                var json = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                var obj = js.Deserialize<Dictionary<string, object>>(json);
                if (obj != null && obj.ContainsKey("usage"))
                {
                    var usage = obj["usage"] as Dictionary<string, object>;
                    if (usage != null)
                    {
                        int pt = usage.ContainsKey("prompt_tokens") ? Convert.ToInt32(usage["prompt_tokens"]) : 0;
                        int ct = usage.ContainsKey("completion_tokens") ? Convert.ToInt32(usage["completion_tokens"]) : 0;
                        int hit = usage.ContainsKey("prompt_cache_hit_tokens") ? Convert.ToInt32(usage["prompt_cache_hit_tokens"]) : 0;
                        Interlocked.Increment(ref _statLlmCalls);
                        Interlocked.Add(ref _statPromptTokens, pt);
                        Interlocked.Add(ref _statCacheHitTokens, hit);
                        Interlocked.Add(ref _statCompletionTokens, ct);
                        UpdateStatsText();
                        lock (_tokenLogLock)
                        {
                            try
                            {
                                File.AppendAllText(System.IO.Path.Combine(BaseDir, "token_usage.log"),
                                    string.Format("[{0:yyyy-MM-dd HH:mm:ss}] prompt={1} (cache_hit={2}), completion={3}, total={4}\r\n",
                                    DateTime.Now, pt, hit, ct, pt + ct), Encoding.UTF8);
                            }
                            catch (Exception ex) { AppendLog("[播报异常] " + ex.Message, "#FF453A"); }
                        }
                    }
                }
                var choices = obj["choices"] as System.Collections.ArrayList;
                if (choices != null && choices.Count > 0)
                {
                    var msg = (choices[0] as Dictionary<string, object>)["message"] as Dictionary<string, object>;
                    string content = msg != null && msg.ContainsKey("content") ? (msg["content"] ?? "").ToString().Trim() : null;
                    if (!string.IsNullOrEmpty(content))
                        content = Regex.Replace(content, @"（[^）]*）|\([^)]*\)", "").Trim();
                    return content;
                }
            }
            catch { }
            return null;
        }

        private static byte[] FetchFishAudioWav(string text, bool excited = false)
        {
            try
            {
                string modelId = (GetActiveCloneModelId(excited) ?? "").Trim();
                if (string.IsNullOrWhiteSpace(modelId) || string.IsNullOrWhiteSpace(_cfg.FishApiKey)) return null;
                string cacheDir = GetCloneCacheDir(GetActiveCloneSlot());
                Directory.CreateDirectory(cacheDir);
                string keyHash = BitConverter.ToString(System.Security.Cryptography.MD5.Create().ComputeHash(Encoding.UTF8.GetBytes(modelId + "|" + text))).Replace("-", "");
                string cacheFile = System.IO.Path.Combine(cacheDir, keyHash + ".wav");
                if (File.Exists(cacheFile)) return File.ReadAllBytes(cacheFile);
                string legacyFile = System.IO.Path.Combine(BaseDir, "voices", "fish_cache", keyHash + ".wav");
                if (File.Exists(legacyFile)) return File.ReadAllBytes(legacyFile);
                if (DateTime.Now < _fishCooldownUntil) return null;

                var js = new JavaScriptSerializer();
                var payload = new { text = text, reference_id = modelId, format = "wav" };
                var req = new HttpRequestMessage(HttpMethod.Post, "https://api.fish.audio/v1/tts");
                req.Headers.Add("Authorization", "Bearer " + _cfg.FishApiKey);
                req.Headers.Add("model", "s2.1-pro-free");
                req.Content = new StringContent(js.Serialize(payload), Encoding.UTF8, "application/json");
                var resp = _fishHttp.SendAsync(req).GetAwaiter().GetResult();
                if (resp.IsSuccessStatusCode)
                {
                    byte[] data = resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                    if (data != null && data.Length > 44)
                    {
                        try { File.WriteAllBytes(cacheFile, data); } catch { }
                        return data;
                    }
                }
            }
            catch { }
            _fishCooldownUntil = DateTime.Now.AddMinutes(10);
            return null;
        }

        private static byte[] FetchGptSovitsWav(string text)
        {
            try
            {
                bool useSlot2 = GetActiveCloneSlot() == "VOICE_CLONE_MODEL_2";
                string baseUrl = useSlot2 && !string.IsNullOrWhiteSpace(_cfg.GptSovitsUrl2) ? _cfg.GptSovitsUrl2 : _cfg.GptSovitsUrl;
                string refWav = useSlot2 && !string.IsNullOrWhiteSpace(_cfg.GptSovitsRefWav2) ? _cfg.GptSovitsRefWav2 : _cfg.GptSovitsRefWav;
                string refText = useSlot2 && !string.IsNullOrWhiteSpace(_cfg.GptSovitsRefWav2) ? (_cfg.GptSovitsRefText2 ?? "") : (_cfg.GptSovitsRefText ?? "");
                if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(refWav)) return null;
                string url = baseUrl.Trim().TrimEnd('/') + "/tts?text=" + Uri.EscapeDataString(text)
                    + "&text_lang=zh&ref_audio_path=" + Uri.EscapeDataString(refWav)
                    + "&prompt_lang=zh&prompt_text=" + Uri.EscapeDataString(refText);
                var resp = _directHttp.GetAsync(url).GetAwaiter().GetResult();
                if (resp.IsSuccessStatusCode) return resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            }
            catch { }
            return null;
        }

        private static void RouteWavBytes(byte[] wav, float gain = 1.35f)
        {
            if (wav == null || wav.Length < 44) return;
            int liveId = _cfg.LiveDevId, monId = _cfg.MonitorDevId;
            bool monOn = _cfg.MonitorOn;
            if (liveId >= 0)
            {
                if (monOn && monId >= 0 && monId != liveId)
                {
                    var t1 = Task.Run(() => NativeWin32.PlayWavBytesToDevice(wav, liveId, gain));
                    var t2 = Task.Run(() => NativeWin32.PlayWavBytesToDevice(wav, monId, gain));
                    Task.WaitAll(t1, t2);
                }
                else NativeWin32.PlayWavBytesToDevice(wav, liveId, gain);
            }
            else if (monOn) NativeWin32.PlayWavBytesToDevice(wav, monId >= 0 ? monId : -1, gain);
        }

        private static void StartBgmWorker()
        {
            var t = new Thread(() =>
            {
                int trackIdx = 0;
                float curGain = 0.38f;
                while (!_stopWorker)
                {
                    try
                    {
                        if (!_cfg.BgmEnabled || !Directory.Exists(BgmDir))
                        {
                            Thread.Sleep(300);
                            continue;
                        }
                        var files = Directory.GetFiles(BgmDir, "*.wav");
                        if (files.Length == 0)
                        {
                            Thread.Sleep(500);
                            continue;
                        }
                        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                        string path = files[trackIdx % files.Length];
                        trackIdx = (trackIdx + 1) % files.Length;
                        StreamBgmWavFile(path, ref curGain);
                    }
                    catch { Thread.Sleep(400); }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private static void StreamBgmWavFile(string path, ref float curGain)
        {
            byte[] wav = File.ReadAllBytes(path);
            if (wav.Length < 44) return;
            int pos = 12, dataOffset = -1, dataLen = 0;
            NativeWin32.WAVEFORMATEX fmt = new NativeWin32.WAVEFORMATEX();
            bool hasFmt = false;
            while (pos + 8 <= wav.Length)
            {
                string cid = Encoding.ASCII.GetString(wav, pos, 4);
                int csz = BitConverter.ToInt32(wav, pos + 4);
                pos += 8;
                if (cid == "fmt " && pos + 16 <= wav.Length)
                {
                    fmt.wFormatTag = BitConverter.ToUInt16(wav, pos);
                    fmt.nChannels = BitConverter.ToUInt16(wav, pos + 2);
                    fmt.nSamplesPerSec = BitConverter.ToUInt32(wav, pos + 4);
                    fmt.nAvgBytesPerSec = BitConverter.ToUInt32(wav, pos + 8);
                    fmt.nBlockAlign = BitConverter.ToUInt16(wav, pos + 12);
                    fmt.wBitsPerSample = BitConverter.ToUInt16(wav, pos + 14);
                    fmt.cbSize = 0;
                    hasFmt = true;
                }
                else if (cid == "data")
                {
                    dataOffset = pos;
                    dataLen = (csz <= 0 || csz > wav.Length - pos) ? (wav.Length - pos) : csz;
                    break;
                }
                if (csz < 0) break;
                pos += csz + (csz % 2);
            }
            if (!hasFmt || dataOffset < 0 || dataLen <= 0 || fmt.wBitsPerSample != 16) return;

            int align = Math.Max(4, (int)fmt.nBlockAlign);
            int chunkBytes = Math.Max(4096, ((int)(fmt.nAvgBytesPerSec / 18) / align) * align);
            int curLive = _cfg.LiveDevId, curMon = _cfg.MonitorDevId;
            bool curMonOn = _cfg.MonitorOn;
            var devs = new List<int>();
            if (curLive >= 0)
            {
                devs.Add(curLive);
                if (curMonOn && curMon >= 0 && curMon != curLive) devs.Add(curMon);
            }
            else if (curMonOn)
            {
                devs.Add(curMon >= 0 ? curMon : -1);
            }
            if (devs.Count == 0) { Thread.Sleep(250); return; }

            var handles = new List<IntPtr>();
            var bufs = new List<IntPtr[]>();
            var hdrs = new List<IntPtr[]>();
            var written = new List<bool[]>();
            int hdrSize = Marshal.SizeOf(typeof(NativeWin32.WAVEHDR));
            try
            {
                foreach (int d in devs)
                {
                    IntPtr hw;
                    if (NativeWin32.waveOutOpen(out hw, d, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0)
                    {
                        if (d == -1 || NativeWin32.waveOutOpen(out hw, -1, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) continue;
                    }
                    handles.Add(hw);
                    bufs.Add(new[] { Marshal.AllocHGlobal(chunkBytes), Marshal.AllocHGlobal(chunkBytes) });
                    var h0 = Marshal.AllocHGlobal(hdrSize);
                    var h1 = Marshal.AllocHGlobal(hdrSize);
                    Marshal.StructureToPtr(new NativeWin32.WAVEHDR(), h0, false);
                    Marshal.StructureToPtr(new NativeWin32.WAVEHDR(), h1, false);
                    hdrs.Add(new[] { h0, h1 });
                    written.Add(new[] { false, false });
                }
                if (handles.Count == 0) { Thread.Sleep(300); return; }

                byte[] scaled = new byte[chunkBytes];
                int cursor = 0, slot = 0;
                while (!_stopWorker && _cfg.BgmEnabled && cursor < dataLen)
                {
                    if (_cfg.LiveDevId != curLive || _cfg.MonitorDevId != curMon || _cfg.MonitorOn != curMonOn) break;
                    float target = _speechActive ? 0.08f : 0.38f;
                    float step = target < curGain ? 0.72f : 0.32f;
                    curGain += (target - curGain) * step;

                    int take = Math.Min(chunkBytes, dataLen - cursor);
                    take = (take / align) * align;
                    if (take <= 0) break;
                    NativeWin32.ApplyPcm16Gain(wav, dataOffset + cursor, scaled, take, curGain);

                    for (int h = 0; h < handles.Count; h++)
                    {
                        IntPtr hw = handles[h];
                        IntPtr pH = hdrs[h][slot];
                        IntPtr pB = bufs[h][slot];
                        if (written[h][slot])
                        {
                            for (int w = 0; w < 50 && !_stopWorker && _cfg.BgmEnabled; w++)
                            {
                                if (NativeWin32.waveOutUnprepareHeader(hw, pH, hdrSize) != 33) break;
                                Thread.Sleep(10);
                            }
                        }
                        Marshal.Copy(scaled, 0, pB, take);
                        var hdr = new NativeWin32.WAVEHDR { lpData = pB, dwBufferLength = (uint)take };
                        Marshal.StructureToPtr(hdr, pH, false);
                        NativeWin32.waveOutPrepareHeader(hw, pH, hdrSize);
                        NativeWin32.waveOutWrite(hw, pH, hdrSize);
                        written[h][slot] = true;
                    }
                    cursor += take;
                    slot = 1 - slot;
                    int waitMs = Math.Max(10, (int)((double)take / Math.Max(1, fmt.nAvgBytesPerSec) * 1000.0) - 12);
                    Thread.Sleep(waitMs);
                }
            }
            finally
            {
                for (int h = 0; h < handles.Count; h++)
                {
                    NativeWin32.waveOutReset(handles[h]);
                    for (int s = 0; s < 2; s++)
                    {
                        for (int w = 0; w < 10; w++)
                        {
                            if (NativeWin32.waveOutUnprepareHeader(handles[h], hdrs[h][s], hdrSize) != 33) break;
                            Thread.Sleep(10);
                        }
                        Marshal.FreeHGlobal(hdrs[h][s]);
                        Marshal.FreeHGlobal(bufs[h][s]);
                    }
                    NativeWin32.waveOutClose(handles[h]);
                }
            }
        }

        private static HttpListener _controlListener;
        private static int _statDirectFeed;
        private static DateTime _lastDirectFeedUtc = DateTime.MinValue;

        private static string ReadHttpBody(HttpListenerRequest req)
        {
            if (req == null || !req.HasEntityBody) return "";
            using (var sr = new StreamReader(req.InputStream, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static void StartLocalControlApi()
        {
            if (_controlListener != null && _controlListener.IsListening) return;
            try
            {
                _controlListener = new HttpListener();
                _controlListener.Prefixes.Add("http://127.0.0.1:8769/");
                _controlListener.Start();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var js = new JavaScriptSerializer();
                    while (_controlListener != null && _controlListener.IsListening && !_stopWorker)
                    {
                        try
                        {
                            var ctx = _controlListener.GetContext();
                            ctx.Response.Headers["Access-Control-Allow-Origin"] = "*";
                            ctx.Response.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
                            ctx.Response.Headers["Access-Control-Allow-Headers"] = "Content-Type";
                            ctx.Response.Headers["Access-Control-Allow-Private-Network"] = "true";
                            if (string.Equals(ctx.Request.HttpMethod, "OPTIONS", StringComparison.OrdinalIgnoreCase))
                            {
                                ctx.Response.StatusCode = 200;
                                ctx.Response.Close();
                                continue;
                            }
                            string path = ctx.Request.Url.AbsolutePath.ToLowerInvariant();
                            string respJson = "{\"ok\":true}";
                            if (path == "/test")
                            {
                                string htmlPath = System.IO.Path.Combine(BaseDir, "零错字测试直播页.html");
                                byte[] htmlBytes = File.Exists(htmlPath)
                                    ? File.ReadAllBytes(htmlPath)
                                    : Encoding.UTF8.GetBytes("<h3>未找到 零错字测试直播页.html</h3>");
                                ctx.Response.ContentType = "text/html; charset=utf-8";
                                ctx.Response.ContentLength64 = htmlBytes.Length;
                                ctx.Response.OutputStream.Write(htmlBytes, 0, htmlBytes.Length);
                                ctx.Response.Close();
                                continue;
                            }
                            else if (path == "/logs")
                            {
                                string[] snap;
                                lock (_recentLogsLock) snap = _recentLogs.ToArray();
                                respJson = js.Serialize(new { ok = true, logs = snap });
                            }
                            else if (path == "/status")
                            {
                                respJson = js.Serialize(new
                                {
                                    ok = true,
                                    running = _isRunning,
                                    bgmEnabled = _cfg.BgmEnabled,
                                    monitorOn = _cfg.MonitorOn,
                                    timerSec = _lastTimerSec,
                                    topProvince = _lastTopProvince,
                                    rankSummary = _currentRankSummary,
                                    guests = _statGuests,
                                    departures = _statDepartures,
                                    observedPresentViewers = ActiveViewers.Count,
                                    vips = _statVips,
                                    gifts = _statGifts,
                                    observedContributionRanks = _observedDonorRanks.Count,
                                    llmCalls = _statLlmCalls,
                                    directFeed = _statDirectFeed
                                });
                            }
                            else if (path == "/feed/chat")
                            {
                                string body = ReadHttpBody(ctx.Request);
                                var lines = new List<string>();
                                string qTxt = ctx.Request.QueryString["text"];
                                if (!string.IsNullOrWhiteSpace(qTxt)) lines.Add(qTxt);
                                if (!string.IsNullOrWhiteSpace(body))
                                {
                                    try
                                    {
                                        var obj = js.Deserialize<Dictionary<string, object>>(body);
                                        if (obj != null)
                                        {
                                            object v;
                                            if (obj.TryGetValue("text", out v) && v != null && !string.IsNullOrWhiteSpace(v.ToString()))
                                                lines.Add(v.ToString());
                                            if (obj.TryGetValue("lines", out v) && v is System.Collections.IEnumerable)
                                            {
                                                foreach (var item in (System.Collections.IEnumerable)v)
                                                    if (item != null && !string.IsNullOrWhiteSpace(item.ToString())) lines.Add(item.ToString());
                                            }
                                        }
                                    }
                                    catch { lines.Add(body.Trim()); }
                                }
                                if (lines.Count > 0 && _mainWin != null)
                                {
                                    _lastDirectFeedUtc = DateTime.UtcNow;
                                    Interlocked.Add(ref _statDirectFeed, lines.Count);
                                    _mainWin.Dispatcher.BeginInvoke(new Action(() =>
                                    {
                                        foreach (var ln in lines)
                                        {
                                            string clean = (ln ?? "").Trim();
                                            if (clean.Length > 0) HandleChatLine(clean);
                                        }
                                    }));
                                }
                                respJson = js.Serialize(new { ok = true, accepted = lines.Count });
                            }
                            else if (path == "/feed/gift")
                            {
                                string body = ReadHttpBody(ctx.Request);
                                string viewer = ctx.Request.QueryString["viewer"] ?? "";
                                string gift = ctx.Request.QueryString["gift"] ?? "";
                                string countStr = ctx.Request.QueryString["count"] ?? "1";
                                string rawText = ctx.Request.QueryString["text"] ?? "";
                                if (!string.IsNullOrWhiteSpace(body))
                                {
                                    try
                                    {
                                        var obj = js.Deserialize<Dictionary<string, object>>(body);
                                        if (obj != null)
                                        {
                                            object v;
                                            if (obj.TryGetValue("viewer", out v) && v != null) viewer = v.ToString();
                                            if (obj.TryGetValue("gift", out v) && v != null) gift = v.ToString();
                                            if (obj.TryGetValue("count", out v) && v != null) countStr = v.ToString();
                                            if (obj.TryGetValue("text", out v) && v != null) rawText = v.ToString();
                                        }
                                    }
                                    catch { rawText = body.Trim(); }
                                }
                                int cnt;
                                if (!int.TryParse(countStr, out cnt) || cnt < 1) cnt = 1;
                                string giftLine = !string.IsNullOrWhiteSpace(rawText)
                                    ? rawText.Trim()
                                    : (!string.IsNullOrWhiteSpace(viewer) && !string.IsNullOrWhiteSpace(gift)
                                        ? string.Format("{0} 送出了 {1} x{2}", viewer.Trim(), gift.Trim(), cnt)
                                        : "");
                                if (!string.IsNullOrEmpty(giftLine) && _mainWin != null)
                                {
                                    _lastDirectFeedUtc = DateTime.UtcNow;
                                    Interlocked.Increment(ref _statDirectFeed);
                                    _mainWin.Dispatcher.BeginInvoke(new Action(() =>
                                    {
                                        ProcessGiftFrame(null, new List<string> { giftLine }, DateTime.UtcNow, false);
                                        CommentOnGift(DateTime.UtcNow, true);
                                    }));
                                }
                                respJson = js.Serialize(new { ok = !string.IsNullOrEmpty(giftLine), line = giftLine });
                            }
                            else if (path == "/feed/timer")
                            {
                                string body = ReadHttpBody(ctx.Request);
                                string text = ctx.Request.QueryString["text"] ?? "";
                                string secStr = ctx.Request.QueryString["sec"] ?? "";
                                if (!string.IsNullOrWhiteSpace(body))
                                {
                                    try
                                    {
                                        var obj = js.Deserialize<Dictionary<string, object>>(body);
                                        if (obj != null)
                                        {
                                            object v;
                                            if (obj.TryGetValue("text", out v) && v != null) text = v.ToString();
                                            if (obj.TryGetValue("sec", out v) && v != null) secStr = v.ToString();
                                        }
                                    }
                                    catch { text = body.Trim(); }
                                }
                                int sec;
                                if (string.IsNullOrWhiteSpace(text) && int.TryParse(secStr, out sec) && sec >= 0)
                                    text = string.Format("{0:D2}:{1:D2}", sec / 60, sec % 60);
                                if (!string.IsNullOrWhiteSpace(text) && _mainWin != null)
                                {
                                    Interlocked.Increment(ref _statDirectFeed);
                                    string tCopy = text.Trim();
                                    _mainWin.Dispatcher.BeginInvoke(new Action(() =>
                                    {
                                        ProcessTimerLines(new List<string> { tCopy }, true);
                                        ProcessTimerLines(new List<string> { tCopy }, true);
                                    }));
                                }
                                respJson = js.Serialize(new { ok = !string.IsNullOrWhiteSpace(text), text = text });
                            }
                            else if (path == "/feed/rank")
                            {
                                string body = ReadHttpBody(ctx.Request);
                                var lines = new List<string>();
                                string qTxt = ctx.Request.QueryString["text"];
                                if (!string.IsNullOrWhiteSpace(qTxt)) lines.Add(qTxt);
                                if (!string.IsNullOrWhiteSpace(body))
                                {
                                    try
                                    {
                                        var obj = js.Deserialize<Dictionary<string, object>>(body);
                                        if (obj != null)
                                        {
                                            object v;
                                            if (obj.TryGetValue("text", out v) && v != null && !string.IsNullOrWhiteSpace(v.ToString()))
                                                lines.Add(v.ToString());
                                            if (obj.TryGetValue("lines", out v) && v is System.Collections.IEnumerable)
                                            {
                                                foreach (var item in (System.Collections.IEnumerable)v)
                                                    if (item != null && !string.IsNullOrWhiteSpace(item.ToString())) lines.Add(item.ToString());
                                            }
                                        }
                                    }
                                    catch { }
                                }
                                if (lines.Count > 0 && _mainWin != null)
                                {
                                    Interlocked.Increment(ref _statDirectFeed);
                                    _mainWin.Dispatcher.BeginInvoke(new Action(() =>
                                    {
                                        UpdateProvinceRankings(lines, DateTime.UtcNow);
                                        UpdateProvinceRankings(lines, DateTime.UtcNow);
                                    }));
                                }
                                respJson = js.Serialize(new { ok = lines.Count > 0, lines = lines.Count });
                            }
                            else if (path == "/speak")
                            {
                                string txt = ctx.Request.QueryString["text"];
                                if (!string.IsNullOrEmpty(txt)) EnqueueSpeech(new SpeechTask { SpeakText = txt }, 2);
                            }
                            else if (path == "/reload")
                            {
                                LoadConfig();
                                if (_mainWin != null) _mainWin.Dispatcher.BeginInvoke(new Action(() => RefreshMarkers()));
                            }
                            else if (path == "/bgm")
                            {
                                string on = ctx.Request.QueryString["on"];
                                if (on == "1" || on == "true") _cfg.BgmEnabled = true;
                                else if (on == "0" || on == "false") _cfg.BgmEnabled = false;
                                SaveConfig();
                            }
                            byte[] bytes = Encoding.UTF8.GetBytes(respJson);
                            ctx.Response.ContentType = "application/json; charset=utf-8";
                            ctx.Response.ContentLength64 = bytes.Length;
                            ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                            ctx.Response.Close();
                        }
                        catch { break; }
                    }
                });
            }
            catch { }
        }

        private static void StartEdgeBridge()
        {
            if (_edgeListener != null && _edgeListener.IsListening) return;
            try
            {
                _edgeListener = new HttpListener();
                _edgeListener.Prefixes.Add("http://127.0.0.1:8768/");
                _edgeListener.Start();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    while (_edgeListener != null && _edgeListener.IsListening)
                    {
                        try
                        {
                            var ctx = _edgeListener.GetContext();
                            byte[] bytes;
                            if (ctx.Request.Url.AbsolutePath == "/next")
                            {
                                EdgeSpeech item;
                                string json = "{\"text\":\"\",\"voice\":\"\"}";
                                if (!_edgeQueue.IsEmpty && DateTime.UtcNow.Ticks >= Interlocked.Read(ref _edgeBusyUntil))
                                {
                                    Interlocked.Exchange(ref _edgeBusyUntil, DateTime.UtcNow.AddSeconds(12).Ticks);
                                    if (_edgeQueue.TryDequeue(out item))
                                        json = new JavaScriptSerializer().Serialize(new { text = item.Text, voice = item.Voice, excited = item.Excited });
                                    else Interlocked.Exchange(ref _edgeBusyUntil, 0);
                                }
                                bytes = Encoding.UTF8.GetBytes(json);
                                ctx.Response.ContentType = "application/json; charset=utf-8";
                            }
                            else if (ctx.Request.Url.AbsolutePath == "/done")
                            {
                                Interlocked.Exchange(ref _edgeBusyUntil, 0);
                                bytes = new byte[0];
                            }
                            else
                            {
                                string p = System.IO.Path.Combine(BaseDir, "edge_voice_fast.html");
                                bytes = File.Exists(p) ? File.ReadAllBytes(p) : Encoding.UTF8.GetBytes("Missing edge_voice.html");
                                ctx.Response.ContentType = "text/html; charset=utf-8";
                            }
                            ctx.Response.ContentLength64 = bytes.Length;
                            ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                            ctx.Response.Close();
                        }
                        catch { break; }
                    }
                });
                string edgeExe = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
                if (File.Exists(edgeExe))
                {
                    string profDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "LiveAssistantEdgeProfile");
                    string args = string.Format("--user-data-dir=\"{0}\" --autoplay-policy=no-user-gesture-required --no-first-run --app=http://127.0.0.1:8768/ --window-size=440,150", profDir);
                    _edgeProc = Process.Start(new ProcessStartInfo(edgeExe, args));
                }
            }
            catch { }
        }

        private static T AwaitOp<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            using (var ev = new ManualResetEventSlim(false))
            {
                op.Completed = (info, status) => ev.Set();
                ev.Wait();
                return op.GetResults();
            }
        }

        private static readonly object _recentLogsLock = new object();
        private static readonly List<string> _recentLogs = new List<string>();

        private static void AppendLog(string text, string hex)
        {
            string entry = DateTime.Now.ToString("HH:mm:ss") + " " + text;
            lock (_recentLogsLock)
            {
                _recentLogs.Add(entry);
                if (_recentLogs.Count > 60) _recentLogs.RemoveAt(0);
            }
            if (_mainWin == null || _txtLog == null) return;
            _mainWin.Dispatcher.BeginInvoke(new Action(() =>
            {
                var p = new Paragraph { Margin = new Thickness(0, 0, 0, 3) };
                p.Inlines.Add(new Run("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text) { Foreground = HexBrush(hex) });
                _txtLog.Document.Blocks.Add(p);
                while (_txtLog.Document.Blocks.Count > 150)
                {
                    _txtLog.Document.Blocks.Remove(_txtLog.Document.Blocks.FirstBlock);
                }
                _txtLog.ScrollToEnd();
            }));
        }
    }
}
