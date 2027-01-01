using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Drawing;
using System.Drawing.Text;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("PontLAN")]
[assembly: AssemblyProduct("PontLAN")]
[assembly: AssemblyDescription("Temporary, code-protected network drive between two PCs on the same LAN")]
[assembly: AssemblyVersion("1.0.8.0")]
[assembly: AssemblyFileVersion("1.0.8.0")]

namespace PontLAN
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct USER_INFO_1
        {
            public string name;
            public string password;
            public int password_age;
            public int priv;
            public string home_dir;
            public string comment;
            public int flags;
            public string script_path;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct USER_INFO_1003
        {
            public string password;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct LOCALGROUP_MEMBERS_INFO_3
        {
            public string domainandname;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHARE_INFO_502
        {
            public string netname;
            public uint type;
            public string remark;
            public int permissions;
            public int max_uses;
            public int current_uses;
            public string path;
            public string passwd;
            public int reserved;
            public IntPtr security_descriptor;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SHARE_INFO_1005
        {
            public int flags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SESSION_INFO_10
        {
            public string cname;
            public string username;
            public int time;
            public int idle_time;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public class NETRESOURCE
        {
            public int dwScope;
            public int dwType;
            public int dwDisplayType;
            public int dwUsage;
            public string lpLocalName;
            public string lpRemoteName;
            public string lpComment;
            public string lpProvider;
        }

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        public static extern int NetUserAdd(string server, int level, ref USER_INFO_1 buf, out int parmErr);

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "NetUserSetInfo")]
        public static extern int NetUserSetPassword(string server, string user, int level, ref USER_INFO_1003 buf, out int parmErr);

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        public static extern int NetUserDel(string server, string user);

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        public static extern int NetLocalGroupAddMembers(string server, string group, int level, ref LOCALGROUP_MEMBERS_INFO_3 buf, int count);

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        public static extern int NetLocalGroupDelMembers(string server, string group, int level, ref LOCALGROUP_MEMBERS_INFO_3 buf, int count);

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        public static extern int NetShareAdd(string server, int level, ref SHARE_INFO_502 buf, out int parmErr);

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        public static extern int NetShareSetInfo(string server, string netname, int level, ref SHARE_INFO_1005 buf, out int parmErr);

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        public static extern int NetShareDel(string server, string netname, int reserved);

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        public static extern int NetSessionEnum(string server, string client, string user, int level, out IntPtr buf, int prefmaxlen, out int entriesRead, out int totalEntries, ref int resume);

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        public static extern int NetSessionDel(string server, string client, string user);

        [DllImport("netapi32.dll")]
        public static extern int NetApiBufferFree(IntPtr buf);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        public static extern int WNetAddConnection2(NETRESOURCE nr, string password, string user, int flags);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        public static extern int WNetCancelConnection2(string name, int flags, bool force);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool LogonUser(string user, string domain, string password, int logonType, int provider, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info, int length, out int returnLength);

        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr handle);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [StructLayout(LayoutKind.Sequential)]
        public struct COPYDATASTRUCT
        {
            public IntPtr dwData;
            public int cbData;
            public IntPtr lpData;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, ref COPYDATASTRUCT lParam);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(uint pid);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport("shell32.dll")]
        public static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);
    }

    struct SessionInfo
    {
        public string Client;
        public int Seconds;
    }

    static class Log
    {
        static readonly object Gate = new object();
        public static readonly string FilePath = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PontLAN"), "PontLAN.log");
        static string role = "app";

        public static void Init(string who)
        {
            role = who;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 512 * 1024)
                {
                    string old = FilePath + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(FilePath, old);
                }
            }
            catch { }
            Write("==== PontLAN " + Assembly.GetExecutingAssembly().GetName().Version + " started as " + who + " | " + Environment.OSVersion.VersionString + " | " + (Environment.Is64BitProcess ? "x64" : "x86") + " ====");
        }

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " [" + role + "] " + message + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        public static void Open()
        {
            try
            {
                if (!File.Exists(FilePath)) Write("(log created)");
                Process.Start("notepad.exe", "\"" + FilePath + "\"");
            }
            catch { }
        }
    }

    static class Core
    {
        public const string UserName = "PontLAN";
        public const string ShareName = "PontLAN$";
        public const string CtlShareName = "PontLAN-ctl$";
        public const string RuleName = "PontLAN SMB (temporary)";
        public const int CodeRotateMinutes = 5;
        public const int ReadMask = 0x1200A9;
        public const int ChangeMask = 0x1301BF;

        public static readonly string StateDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PontLAN");
        public static readonly string StateFile = Path.Combine(StateDir, "state.txt");
        public static readonly string CtlDir = Path.Combine(StateDir, "ctl");
        public static readonly Encoding Utf8 = new UTF8Encoding(false);

        const string HideKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList";
        const string PolicyKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
        const string LatfpName = "LocalAccountTokenFilterPolicy";
        const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        const string SecretAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

        public static string MachineAccount
        {
            get { return Environment.MachineName + "\\" + UserName; }
        }

        public static bool IsAdmin()
        {
            using (var id = WindowsIdentity.GetCurrent())
            {
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        public static string RandomString(string alphabet, int length)
        {
            int limit = 256 - (256 % alphabet.Length);
            var sb = new StringBuilder();
            var buf = new byte[1];
            using (var rng = RandomNumberGenerator.Create())
            {
                while (sb.Length < length)
                {
                    rng.GetBytes(buf);
                    if (buf[0] < limit) sb.Append(alphabet[buf[0] % alphabet.Length]);
                }
            }
            return sb.ToString();
        }

        public static string NewCode()
        {
            string s = RandomString(CodeAlphabet, 12);
            return s.Substring(0, 4) + "-" + s.Substring(4, 4) + "-" + s.Substring(8, 4);
        }

        public static string NewSecret()
        {
            return "Xx9-" + RandomString(SecretAlphabet, 40);
        }

        public static string NormalizeCode(string input)
        {
            string raw = Regex.Replace((input ?? "").ToUpperInvariant(), "[^A-Z0-9]", "");
            if (raw.Length != 12) return null;
            return raw.Substring(0, 4) + "-" + raw.Substring(4, 4) + "-" + raw.Substring(8, 4);
        }

        static RegistryKey Hklm()
        {
            return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        }

        static void Check(int rc, string whatKey)
        {
            if (rc == 0) return;
            string extra = "";
            if (rc == 2245) extra = L.T("err_policy");
            if (rc == 2224) extra = L.T("err_leftover_user");
            if (rc == 2118) extra = L.T("err_leftover_share");
            if (rc == 5) extra = L.T("err_denied");
            throw new Exception(L.F("err_failed", L.T(whatKey), rc) + extra);
        }

        static void Try(Action a)
        {
            try { a(); } catch { }
        }

        public static Dictionary<string, string> ReadState()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(StateFile))
                {
                    foreach (var line in File.ReadAllLines(StateFile, Utf8))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1);
                    }
                }
            }
            catch { }
            return d;
        }

        public static void SetState(string key, string value)
        {
            var d = ReadState();
            d[key] = value;
            Directory.CreateDirectory(StateDir);
            File.WriteAllLines(StateFile, d.Select(kv => kv.Key + "=" + kv.Value).ToArray(), Utf8);
        }

        static void RemoveState(string key)
        {
            var d = ReadState();
            if (!d.Remove(key)) return;
            File.WriteAllLines(StateFile, d.Select(kv => kv.Key + "=" + kv.Value).ToArray(), Utf8);
        }

        static string Get(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) && v.Length > 0 ? v : null;
        }

        public static void EnsureServerService()
        {
            using (var sc = new ServiceController("LanmanServer"))
            {
                if (sc.Status == ServiceControllerStatus.Running) return;
                try
                {
                    sc.Start();
                    sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
                }
                catch (Exception ex)
                {
                    throw new Exception(L.F("err_service", ex.Message));
                }
            }
        }

        public static void CreateUser(string password)
        {
            var ui = new Native.USER_INFO_1
            {
                name = UserName,
                password = password,
                priv = 1,
                comment = "Temporary PontLAN account",
                flags = 0x1 | 0x40 | 0x10000
            };
            int pe;
            Check(Native.NetUserAdd(null, 1, ref ui, out pe), "op_create_account");
            using (var k = Hklm().CreateSubKey(HideKey))
            {
                k.SetValue(UserName, 0, RegistryValueKind.DWord);
            }
        }

        public static void SetPassword(string password)
        {
            var ui = new Native.USER_INFO_1003 { password = password };
            int pe;
            Check(Native.NetUserSetPassword(null, UserName, 1003, ref ui, out pe), "op_change_password");
        }

        public static SecurityIdentifier GetUserSid()
        {
            return (SecurityIdentifier)new NTAccount(Environment.MachineName, UserName).Translate(typeof(SecurityIdentifier));
        }

        static string AdminsGroupName()
        {
            string full = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null).Translate(typeof(NTAccount)).Value;
            int i = full.LastIndexOf('\\');
            return i >= 0 ? full.Substring(i + 1) : full;
        }

        public static bool IsDriveRoot(string path)
        {
            string full = Path.GetFullPath(path).TrimEnd('\\');
            string root = (Path.GetPathRoot(full) ?? "").TrimEnd('\\');
            return string.Equals(full, root, StringComparison.OrdinalIgnoreCase);
        }

        public static void AddAce(string path, SecurityIdentifier sid, bool readOnly)
        {
            var rights = readOnly ? FileSystemRights.ReadAndExecute : FileSystemRights.Modify;
            var rule = new FileSystemAccessRule(sid, rights, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow);
            var dir = new DirectoryInfo(path);
            var acl = dir.GetAccessControl(AccessControlSections.Access);
            acl.AddAccessRule(rule);
            dir.SetAccessControl(acl);
        }

        static void RemoveAce(string path, SecurityIdentifier sid)
        {
            var dir = new DirectoryInfo(path);
            var acl = dir.GetAccessControl(AccessControlSections.Access);
            acl.PurgeAccessRules(sid);
            dir.SetAccessControl(acl);
        }

        public static void CreateCtlDir(SecurityIdentifier userSid)
        {
            Directory.CreateDirectory(StateDir);
            if (Directory.Exists(CtlDir)) Directory.Delete(CtlDir, true);
            var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            var sec = new DirectorySecurity();
            sec.SetAccessRuleProtection(true, false);
            sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(userSid, FileSystemRights.Modify, inherit, PropagationFlags.None, AccessControlType.Allow));
            Directory.CreateDirectory(CtlDir, sec);
        }

        public static bool AddShare(string name, string path, SecurityIdentifier sid, int mask, bool compress)
        {
            var sd = new RawSecurityDescriptor("D:(A;;0x" + mask.ToString("x") + ";;;" + sid.Value + ")");
            var bytes = new byte[sd.BinaryLength];
            sd.GetBinaryForm(bytes, 0);
            IntPtr p = Marshal.AllocHGlobal(bytes.Length);
            int pe;
            try
            {
                Marshal.Copy(bytes, 0, p, bytes.Length);
                var si = new Native.SHARE_INFO_502
                {
                    netname = name,
                    type = 0x40000000u,
                    remark = "PontLAN temporary share",
                    permissions = 0,
                    max_uses = 1,
                    current_uses = 0,
                    path = path,
                    passwd = null,
                    reserved = 0,
                    security_descriptor = p
                };
                Check(Native.NetShareAdd(null, 502, ref si, out pe), "op_create_share");
            }
            finally
            {
                Marshal.FreeHGlobal(p);
            }
            int rc = 1;
            if (compress)
            {
                var full = new Native.SHARE_INFO_1005 { flags = 0x8000 | 0x30 | 0x100000 };
                rc = Native.NetShareSetInfo(null, name, 1005, ref full, out pe);
                if (rc == 0) return true;
            }
            var flags = new Native.SHARE_INFO_1005 { flags = 0x8000 | 0x30 };
            rc = Native.NetShareSetInfo(null, name, 1005, ref flags, out pe);
            if (rc != 0)
            {
                Native.NetShareDel(null, name, 0);
                Check(rc, "op_encrypt");
            }
            return false;
        }

        static int RunHidden(string file, string args)
        {
            var psi = new ProcessStartInfo(file, args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (var p = Process.Start(psi))
            {
                p.WaitForExit(20000);
                return p.HasExited ? p.ExitCode : -1;
            }
        }

        public static void OpenFirewall()
        {
            RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"" + RuleName + "\"");
            int rc = RunHidden("netsh.exe", "advfirewall firewall add rule name=\"" + RuleName + "\" dir=in action=allow protocol=TCP localport=445 remoteip=localsubnet profile=any");
            if (rc != 0) throw new Exception(L.F("err_firewall", rc));
        }

        public static List<SessionInfo> GetSessions()
        {
            var list = new List<SessionInfo>();
            IntPtr buf;
            int read, total, resume = 0;
            int rc = Native.NetSessionEnum(null, null, UserName, 10, out buf, -1, out read, out total, ref resume);
            try
            {
                if (rc == 0 && buf != IntPtr.Zero)
                {
                    int size = Marshal.SizeOf(typeof(Native.SESSION_INFO_10));
                    for (int i = 0; i < read; i++)
                    {
                        var s = (Native.SESSION_INFO_10)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + (long)i * size), typeof(Native.SESSION_INFO_10));
                        if (!string.Equals(s.username, UserName, StringComparison.OrdinalIgnoreCase)) continue;
                        list.Add(new SessionInfo { Client = (s.cname ?? "").TrimStart('\\'), Seconds = s.time });
                    }
                }
            }
            finally
            {
                if (buf != IntPtr.Zero) Native.NetApiBufferFree(buf);
            }
            return list;
        }

        public static void EnableRemoteAdmin()
        {
            var st = ReadState();
            using (var k = Hklm().CreateSubKey(PolicyKey))
            {
                if (Get(st, "LatfpPrev") == null)
                {
                    object v = k.GetValue(LatfpName);
                    SetState("LatfpPrev", v == null ? "absent" : Convert.ToInt32(v).ToString());
                }
                k.SetValue(LatfpName, 1, RegistryValueKind.DWord);
            }
            var m = new Native.LOCALGROUP_MEMBERS_INFO_3 { domainandname = MachineAccount };
            int rc = Native.NetLocalGroupAddMembers(null, AdminsGroupName(), 3, ref m, 1);
            if (rc != 0 && rc != 1378) Check(rc, "op_admin_rights");
        }

        public static void DropRemoteAdmin()
        {
            RestoreRemoteAdmin(ReadState());
            RemoveState("LatfpPrev");
            var m = new Native.LOCALGROUP_MEMBERS_INFO_3 { domainandname = MachineAccount };
            Native.NetLocalGroupDelMembers(null, AdminsGroupName(), 3, ref m, 1);
        }

        static void RestoreRemoteAdmin(Dictionary<string, string> st)
        {
            string prev = Get(st, "LatfpPrev");
            if (prev == null) return;
            using (var k = Hklm().CreateSubKey(PolicyKey))
            {
                if (prev == "absent") k.DeleteValue(LatfpName, false);
                else k.SetValue(LatfpName, int.Parse(prev), RegistryValueKind.DWord);
            }
        }

        static bool TokenHasAdmins(IntPtr token)
        {
            int len;
            Native.GetTokenInformation(token, 2, IntPtr.Zero, 0, out len);
            if (len <= 0) return false;
            IntPtr buf = Marshal.AllocHGlobal(len);
            try
            {
                if (!Native.GetTokenInformation(token, 2, buf, len, out len)) return false;
                int count = Marshal.ReadInt32(buf);
                var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                int entry = IntPtr.Size * 2;
                for (int i = 0; i < count; i++)
                {
                    IntPtr sidPtr = Marshal.ReadIntPtr(buf, IntPtr.Size + i * entry);
                    if (new SecurityIdentifier(sidPtr) == admins) return true;
                }
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        public static bool ValidateAdmin(string account, string password, out string reason)
        {
            reason = "fail_badpass";
            account = (account ?? "").Trim();
            if (account.Length == 0 || string.IsNullOrEmpty(password)) return false;
            var attempts = new List<string[]>();
            int slash = account.IndexOf('\\');
            bool msa = false;
            if (slash > 0)
            {
                string dom = account.Substring(0, slash);
                string name = account.Substring(slash + 1);
                if (dom == "." || string.Equals(dom, Environment.MachineName, StringComparison.OrdinalIgnoreCase)) dom = ".";
                attempts.Add(new[] { name, dom });
            }
            else if (account.Contains("@"))
            {
                msa = true;
                attempts.Add(new[] { account, "MicrosoftAccount" });
                attempts.Add(new[] { account, null });
            }
            else
            {
                attempts.Add(new[] { account, "." });
            }
            Log.Write("Admin check: " + (msa ? "Microsoft account" : "local account") + ", " + attempts.Count + " format(s)");
            foreach (var a in attempts)
            {
                IntPtr token;
                bool ok = Native.LogonUser(a[0], a[1], password, 3, 0, out token);
                int err = ok ? 0 : Marshal.GetLastWin32Error();
                if (!ok && (err == 1385 || err == 1327))
                {
                    ok = Native.LogonUser(a[0], a[1], password, 2, 0, out token);
                    err = ok ? 0 : Marshal.GetLastWin32Error();
                }
                Log.Write("Admin check format " + (a[1] ?? "(none)") + ": " + (ok ? "signed in" : "error " + err));
                if (ok)
                {
                    try
                    {
                        if (TokenHasAdmins(token)) return true;
                        reason = "fail_notadmin";
                        return false;
                    }
                    finally
                    {
                        Native.CloseHandle(token);
                    }
                }
                if (err == 1909 || err == 1793 || err == 1331)
                {
                    reason = "fail_lockedout";
                    return false;
                }
            }
            return false;
        }

        public static void WipeAndDelete(string path)
        {
            try
            {
                long len = new FileInfo(path).Length;
                File.WriteAllBytes(path, new byte[len]);
            }
            catch { }
            Try(() => File.Delete(path));
        }

        public static void Cleanup()
        {
            var st = ReadState();
            Try(() => Native.NetSessionDel(null, null, UserName));
            Try(() => Native.NetShareDel(null, ShareName, 0));
            Try(() => Native.NetShareDel(null, CtlShareName, 0));
            string path = Get(st, "Path");
            string sid = Get(st, "Sid");
            if (sid == null) Try(() => sid = GetUserSid().Value);
            if (Get(st, "Ace") == "1" && path != null && sid != null && Directory.Exists(path))
            {
                Try(() => RemoveAce(path, new SecurityIdentifier(sid)));
            }
            Try(() => RestoreRemoteAdmin(st));
            Try(() => Native.NetUserDel(null, UserName));
            Try(() => RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"" + RuleName + "\""));
            Try(() =>
            {
                using (var k = Hklm().OpenSubKey(HideKey, true))
                {
                    if (k != null) k.DeleteValue(UserName, false);
                }
            });
            Try(() => { if (Directory.Exists(CtlDir)) Directory.Delete(CtlDir, true); });
            Try(() => File.Delete(StateFile));
        }

        public static List<string[]> GetLanAddresses()
        {
            var found = new List<KeyValuePair<int, string[]>>();
            string[] skip = { "vmware", "virtualbox", "hyper-v", "vethernet", "tap-", "wireguard", "bluetooth", "loopback" };
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                if (skip.Any(k => desc.Contains(k))) continue;
                var props = ni.GetIPProperties();
                bool hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                bool wifi = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    string ip = ua.Address.ToString();
                    if (ip.StartsWith("169.254.")) found.Add(new KeyValuePair<int, string[]>(0, new[] { ip, "kind_direct" }));
                    else if (ip == "192.168.137.1") found.Add(new KeyValuePair<int, string[]>(1, new[] { ip, "kind_hotspot" }));
                    else if (hasGateway) found.Add(new KeyValuePair<int, string[]>(2, new[] { ip, wifi ? "kind_router_wifi" : "kind_router_cable" }));
                    else found.Add(new KeyValuePair<int, string[]>(3, new[] { ip, "kind_other" }));
                }
            }
            var seen = new HashSet<string>();
            return found.OrderBy(f => f.Key).Select(f => f.Value).Where(v => seen.Add(v[0])).ToList();
        }

        public static string FreeLetter()
        {
            var used = new HashSet<char>();
            foreach (var d in DriveInfo.GetDrives()) used.Add(char.ToUpperInvariant(d.Name[0]));
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey("Network"))
                {
                    if (k != null) foreach (var n in k.GetSubKeyNames()) if (n.Length > 0) used.Add(char.ToUpperInvariant(n[0]));
                }
            }
            catch { }
            foreach (char c in "ZYXWVUTSRQPONMLKJIHGFED")
            {
                if (!used.Contains(c)) return c.ToString();
            }
            return null;
        }
    }

    static class L
    {
        public static bool Fr;
        const string RegKey = @"Software\PontLAN";

        static readonly Dictionary<string, string[]> Map = new Dictionary<string, string[]>
        {
            { "subtitle", new[] { "Temporary network drive between two PCs", "Lecteur réseau temporaire entre deux PC" } },
            { "tile_server_title", new[] { "Share this PC", "Partager ce PC" } },
            { "tile_server_desc", new[] { "Show a code and let another PC open a folder or a drive of this one.", "Affichez un code et laissez un autre PC ouvrir un dossier ou un disque de celui-ci." } },
            { "tile_client_title", new[] { "Connect to a PC", "Se connecter à un PC" } },
            { "tile_client_desc", new[] { "Type the code shown on the other PC: its files appear as a drive.", "Saisissez le code affiché sur l'autre PC : ses fichiers apparaissent comme un lecteur." } },
            { "footer", new[] { "Beta version  ·  Local network only", "Version bêta  ·  Réseau local uniquement" } },
            { "srv_card_what", new[] { "What to share", "Que partager" } },
            { "srv_readonly_t", new[] { "Read-only", "Lecture seule" } },
            { "srv_readonly_d", new[] { "The receiver can copy, but not move or delete.", "Le receveur peut copier, mais ni déplacer ni supprimer." } },
            { "srv_compress_t", new[] { "Compression", "Compression" } },
            { "srv_compress_d", new[] { "Faster for documents, useless for photos and videos.", "Plus rapide pour les documents, inutile pour photos et vidéos." } },
            { "srv_addr_hint", new[] { "The receiver types one of them. Click to copy.", "Le receveur en saisit une. Cliquez pour copier." } },
            { "srv_card_wifi", new[] { "Direct Wi-Fi", "Wi-Fi direct" } },
            { "srv_wifi_desc", new[] { "The two PCs talk directly, without the router.", "Les deux PC communiquent directement, sans la box." } },
            { "srv_no_code_yet", new[] { "Start sharing to get a code and the addresses.", "Démarrez le partage pour obtenir le code et les adresses." } },
            { "copied", new[] { "Copied!", "Copié !" } },
            { "cli_card_server", new[] { "Server", "Serveur" } },
            { "cli_asadmin_d", new[] { "Asks for an administrator password of the server.", "Demande un mot de passe administrateur du serveur." } },
            { "cli_card_drive", new[] { "Drive", "Lecteur" } },
            { "cli_no_drive", new[] { "No drive yet", "Aucun lecteur" } },
            { "cli_no_drive_d", new[] { "Connect to a server to see its files here.", "Connectez-vous à un serveur pour voir ses fichiers." } },
            { "badge_admin", new[] { "Administrator", "Administrateur" } },
            { "badge_direct", new[] { "Direct Wi-Fi {0}", "Wi-Fi direct {0}" } },
            { "badge_router", new[] { "Via router", "Via la box" } },
            { "adm_header", new[] { "Administrator access", "Accès administrateur" } },
            { "adm_warn_title", new[] { "Full rights on the server", "Tous les droits sur le serveur" } },
            { "st_connecting", new[] { "Receiver connecting: {0}\nThe code stays valid until the connection is confirmed.", "Connexion du receveur : {0}\nLe code reste valable jusqu'à la confirmation." } },
            { "fail_msa_hint", new[] { "Microsoft account: type its e-mail and its password (not the PIN). If you always sign in to the server with a PIN, Windows may not know this password yet: sign in once on the server with the password, then try again.", "Compte Microsoft : saisissez son e-mail et son mot de passe (pas le code PIN). Si vous ouvrez toujours la session du serveur avec un code PIN, Windows ne connaît peut-être pas encore ce mot de passe : ouvrez une fois la session du serveur avec le mot de passe, puis réessayez." } },
            { "fail_lockedout", new[] { "Windows has temporarily locked this account after too many wrong passwords. Wait about 10 minutes, then try again.", "Windows a bloqué ce compte temporairement après trop de mauvais mots de passe. Attendez une dizaine de minutes, puis réessayez." } },
            { "fail_locked", new[] { "Too many wrong passwords: administrator access is blocked for this transfer. The transfer itself keeps working.", "Trop de mauvais mots de passe : l'accès administrateur est bloqué pour ce transfert. Le transfert, lui, continue." } },
            { "log_btn", new[] { "Log", "Journal" } },
            { "app_question", new[] { "What do you want to do on this PC?", "Que voulez-vous faire sur ce PC ?" } },
            { "start_server", new[] { "Share this PC  (server)", "Partager ce PC  (serveur)" } },
            { "start_client", new[] { "Connect to a PC  (receiver)", "Se connecter à un PC  (receveur)" } },
            { "language", new[] { "Language", "Langue" } },

            { "srv_title", new[] { "PontLAN - Server", "PontLAN - Serveur" } },
            { "srv_folder", new[] { "Folder or drive", "Dossier ou disque" } },
            { "srv_browse", new[] { "Browse...", "Parcourir..." } },
            { "srv_readonly", new[] { "Read-only (receiver can copy, not move or delete)", "Lecture seule (copier oui, déplacer ou supprimer non)" } },
            { "srv_compress", new[] { "Compression (helps documents, not photos/videos)", "Compression (utile pour documents, pas photos/vidéos)" } },
            { "srv_start", new[] { "Start sharing", "Démarrer le partage" } },
            { "srv_hotspot_on", new[] { "Create", "Créer" } },
            { "srv_hotspot_off", new[] { "Stop", "Arrêter" } },
            { "srv_hotspot_busy", new[] { "Please wait...", "Patientez..." } },
            { "srv_hotspot_info", new[] { "Wi-Fi: {0}\nPassword: {1}    ·    {2}", "Wi-Fi : {0}\nMot de passe : {1}    ·    {2}" } },
            { "srv_addr", new[] { "Address of this PC", "Adresse de ce PC" } },
            { "srv_code", new[] { "Temporary code", "Code temporaire" } },
            { "srv_end", new[] { "End transfer", "Terminer le transfert" } },
            { "kind_direct", new[] { "direct cable", "câble direct" } },
            { "kind_hotspot", new[] { "hotspot (direct Wi-Fi)", "point d'accès (Wi-Fi direct)" } },
            { "kind_router_wifi", new[] { "via router (Wi-Fi)", "via la box (Wi-Fi)" } },
            { "kind_router_cable", new[] { "via router (cable)", "via la box (câble)" } },
            { "kind_other", new[] { "other network", "autre réseau" } },

            { "st_idle", new[] { "Not sharing.", "Pas de partage en cours." } },
            { "st_preparing", new[] { "Preparing...", "Préparation..." } },
            { "st_acl", new[] { "Granting access to the folder (can take a while on big folders)...", "Attribution des droits sur le dossier (peut être long sur un gros dossier)..." } },
            { "st_share", new[] { "Creating the share...", "Création du partage..." } },
            { "st_waiting", new[] { "Waiting for the receiver...\nNew code in {0}:{1:00}", "En attente du receveur...\nNouveau code dans {0}:{1:00}" } },
            { "st_connected", new[] { "Connected: {0}\nNo time limit. The code is used up, nobody else can join.", "Connecté : {0}\nSans limite de temps. Le code est grillé, personne d'autre ne peut entrer." } },
            { "st_connected_admin", new[] { "Connected WITH ADMINISTRATOR RIGHTS: {0}\nPress End transfer as soon as you are done.", "Connecté AVEC LES DROITS ADMINISTRATEUR : {0}\nAppuyez sur Terminer le transfert dès que c'est fini." } },
            { "st_unlocking", new[] { "Unlocking administrator rights for the receiver...", "Déverrouillage des droits administrateur pour le receveur..." } },
            { "st_stopping", new[] { "Stopping and cleaning up...", "Arrêt et nettoyage..." } },
            { "st_ended", new[] { "Transfer ended. Everything was cleaned up.", "Transfert terminé. Tout a été nettoyé." } },
            { "st_receiver_left", new[] { "The receiver ended the transfer (or went offline). Share closed and cleaned up.", "Le receveur a terminé le transfert (ou s'est déconnecté). Partage fermé et nettoyé." } },
            { "st_no_return", new[] { "The receiver did not come back after unlocking admin rights. Share closed and cleaned up.", "Le receveur n'est pas revenu après le déverrouillage admin. Partage fermé et nettoyé." } },
            { "st_too_many", new[] { "3 wrong administrator passwords from the receiver: sharing stopped.", "3 mauvais mots de passe administrateur reçus : partage arrêté." } },
            { "st_nocompress", new[] { "Compression is not supported on this PC, it was turned off.", "La compression n'est pas prise en charge sur ce PC, elle a été désactivée." } },

            { "msg_pick_folder", new[] { "Pick a folder or a drive to share first.", "Choisissez d'abord un dossier ou un disque à partager." } },
            { "msg_start_failed", new[] { "Could not start sharing:\n\n{0}", "Impossible de démarrer le partage :\n\n{0}" } },
            { "dlg_browse", new[] { "Pick the folder or drive the receiver will see", "Choisissez le dossier ou le disque que verra le receveur" } },
            { "msg_need_admin", new[] { "Server mode needs administrator rights (it creates the temporary account and share).", "Le mode serveur a besoin des droits administrateur (il crée le compte et le partage temporaires)." } },
            { "msg_already", new[] { "PontLAN is already sharing on this PC.", "PontLAN partage déjà sur ce PC." } },
            { "msg_not_connected", new[] { "PontLAN is not connected anymore.", "PontLAN n'est plus connecté." } },

            { "hs_noprofile", new[] { "Windows needs an internet connection to share before it can create a hotspot.", "Windows a besoin d'une connexion internet à partager pour créer un point d'accès." } },
            { "hs_failed", new[] { "Windows refused to start the hotspot ({0}). The Wi-Fi card or its driver may not support it.", "Windows a refusé de démarrer le point d'accès ({0}). La carte Wi-Fi ou son pilote ne le gère peut-être pas." } },
            { "hs_fallback", new[] { "6 GHz refused by the card or its driver: using 5 GHz instead.", "6 GHz refusé par la carte ou son pilote : passage en 5 GHz." } },
            { "hs_6ghz_hint", new[] { "Receiver can't see this Wi-Fi? Its card is not Wi-Fi 6E: switch to 5 GHz.", "Le receveur ne voit pas ce Wi-Fi ? Sa carte n'est pas Wi-Fi 6E : passez en 5 GHz." } },
            { "st_switching", new[] { "The receiver is switching to direct Wi-Fi ({0})...", "Le receveur passe en Wi-Fi direct ({0})..." } },
            { "cli_direct", new[] { "Switch to direct Wi-Fi (automatic)", "Passer en Wi-Fi direct (automatique)" } },
            { "cst_dw_asking", new[] { "Asking the server for a direct Wi-Fi at {0}...", "Demande d'un Wi-Fi direct en {0} au serveur..." } },
            { "cst_dw_looking", new[] { "Looking for the Wi-Fi \"{0}\" ({1})...", "Recherche du Wi-Fi « {0} » ({1})..." } },
            { "cst_dw_joining", new[] { "Joining \"{0}\"...", "Connexion à « {0} »..." } },
            { "cst_dw_back", new[] { "Going back to the router Wi-Fi...", "Retour au Wi-Fi de la box..." } },
            { "cst_dw_done", new[] { "Connected through DIRECT Wi-Fi ({0}) on drive {1}:\nKeep this window open while you work.", "Connecté en Wi-Fi DIRECT ({0}) sur le lecteur {1}:\nGardez cette fenêtre ouverte pendant le transfert." } },
            { "cst_dw_failed", new[] { "Direct Wi-Fi failed: {0}\nStill connected through the router.", "Échec du Wi-Fi direct : {0}\nToujours connecté via la box." } },
            { "dw_nowifi", new[] { "this PC has no Wi-Fi card.", "ce PC n'a pas de carte Wi-Fi." } },
            { "dw_location", new[] { "Windows blocks the Wi-Fi scan. Turn on Settings > Privacy & security > Location > Let desktop apps access your location.", "Windows bloque la recherche Wi-Fi. Activez Paramètres > Confidentialité et sécurité > Localisation > Autoriser les applications de bureau à accéder à votre localisation." } },
            { "dw_notseen", new[] { "this PC can't see the direct Wi-Fi.", "ce PC ne voit pas le Wi-Fi direct." } },
            { "dw_join_failed", new[] { "could not join the direct Wi-Fi.", "impossible de rejoindre le Wi-Fi direct." } },
            { "dw_server_failed", new[] { "the server could not create the direct Wi-Fi ({0}).", "le serveur n'a pas pu créer le Wi-Fi direct ({0})." } },
            { "dw_lost", new[] { "the connection to the server was lost.", "la connexion au serveur a été perdue." } },
            { "hs_error", new[] { "Direct Wi-Fi error: {0}", "Erreur du Wi-Fi direct : {0}" } },

            { "err_failed", new[] { "{0} failed (error {1}).", "{0} : échec (erreur {1})." } },
            { "op_create_account", new[] { "Creating the temporary account", "Création du compte temporaire" } },
            { "op_change_password", new[] { "Changing the temporary password", "Changement du mot de passe temporaire" } },
            { "op_create_share", new[] { "Creating the share", "Création du partage" } },
            { "op_encrypt", new[] { "Turning on SMB encryption", "Activation du chiffrement SMB" } },
            { "op_admin_rights", new[] { "Giving administrator rights to the temporary account", "Attribution des droits administrateur au compte temporaire" } },
            { "err_policy", new[] { " The local password policy refused the temporary code.", " La stratégie de mot de passe locale a refusé le code temporaire." } },
            { "err_leftover_user", new[] { " A leftover PontLAN account already exists, restart the app.", " Un ancien compte PontLAN existe encore, relancez l'application." } },
            { "err_leftover_share", new[] { " A leftover PontLAN share already exists, restart the app.", " Un ancien partage PontLAN existe encore, relancez l'application." } },
            { "err_denied", new[] { " Access denied.", " Accès refusé." } },
            { "err_service", new[] { "The Windows 'Server' service (LanmanServer) could not be started. Is it disabled? {0}", "Le service Windows « Serveur » (LanmanServer) n'a pas pu démarrer. Est-il désactivé ? {0}" } },
            { "err_firewall", new[] { "Opening the firewall for file sharing failed (netsh exit code {0}).", "L'ouverture du pare-feu pour le partage a échoué (code netsh {0})." } },

            { "cli_title", new[] { "PontLAN - Receiver", "PontLAN - Receveur" } },
            { "cli_addr", new[] { "Address shown on the server", "Adresse affichée sur le serveur" } },
            { "cli_asadmin", new[] { "Connect as administrator", "Se connecter en administrateur" } },
            { "cli_connect", new[] { "Connect", "Se connecter" } },
            { "cli_open", new[] { "Open drive", "Ouvrir le lecteur" } },
            { "cli_admin", new[] { "Administrator access...", "Accès administrateur..." } },
            { "cli_hint", new[] { "Access denied on a folder?\nRight-click it > Show more options > Open with administrator access, or click Administrator access.", "Accès refusé sur un dossier ?\nClic droit dessus > Afficher plus d'options > Ouvrir avec l'accès administrateur, ou cliquez sur Accès administrateur." } },
            { "cli_verb", new[] { "Open with administrator access (PontLAN)", "Ouvrir avec l'accès administrateur (PontLAN)" } },

            { "cst_idle", new[] { "Not connected.", "Non connecté." } },
            { "cst_need_addr", new[] { "Type the address shown on the server.", "Tapez l'adresse affichée sur le serveur." } },
            { "cst_need_code", new[] { "The code has 12 characters (e.g. K7F2-9QXM-4HTR).", "Le code fait 12 caractères (ex. K7F2-9QXM-4HTR)." } },
            { "cst_no_letter", new[] { "No free drive letter on this PC.", "Plus aucune lettre de lecteur libre sur ce PC." } },
            { "cst_connecting", new[] { "Connecting...", "Connexion..." } },
            { "cst_connected", new[] { "Connected. The server's files are on drive {0}:\nKeep this window open while you work.", "Connecté. Les fichiers du serveur sont sur le lecteur {0}:\nGardez cette fenêtre ouverte pendant le transfert." } },
            { "cst_connected_admin", new[] { "Connected WITH ADMINISTRATOR RIGHTS on drive {0}:\nPress End transfer as soon as you are done.", "Connecté AVEC LES DROITS ADMINISTRATEUR sur le lecteur {0}:\nAppuyez sur Terminer le transfert dès que c'est fini." } },
            { "cst_ended", new[] { "Transfer ended. The drive is gone.", "Transfert terminé. Le lecteur a disparu." } },
            { "cst_lost", new[] { "Connection closed: the server ended the transfer, or a PC / the network went down.", "Connexion fermée : le serveur a terminé le transfert, ou un PC / le réseau a lâché." } },
            { "cst_not_on_drive", new[] { "That folder is not on the PontLAN drive.", "Ce dossier n'est pas sur le lecteur PontLAN." } },
            { "cst_asking", new[] { "Asking the server for administrator access...", "Demande de l'accès administrateur au serveur..." } },
            { "cst_unreachable", new[] { "Could not reach the server: {0}", "Serveur injoignable : {0}" } },
            { "cst_no_answer", new[] { "No answer from the server.", "Pas de réponse du serveur." } },
            { "cst_refused", new[] { "Refused: {0}", "Refusé : {0}" } },
            { "cst_reconnecting", new[] { "Reconnecting with administrator rights...", "Reconnexion avec les droits administrateur..." } },
            { "cst_reconnect_failed", new[] { "Reconnection failed: {0}", "Échec de la reconnexion : {0}" } },

            { "fail_badpass", new[] { "Wrong account name or password.", "Nom de compte ou mot de passe incorrect." } },
            { "fail_notadmin", new[] { "This account is not an administrator of the server.", "Ce compte n'est pas administrateur du serveur." } },
            { "fail_left", new[] { "{0} attempt(s) left.", "Encore {0} essai(s)." } },
            { "fail_none_left", new[] { "No attempts left: administrator access is blocked for this transfer. The transfer itself keeps working.", "Plus d'essai : l'accès administrateur est bloqué pour ce transfert. Le transfert, lui, continue." } },

            { "ce_badcode", new[] { "Wrong code (it changes every 5 minutes, check the server screen).", "Code incorrect (il change toutes les 5 minutes, regardez l'écran du serveur)." } },
            { "ce_notfound", new[] { "Server not found. Check the address and that both PCs are on the same network.", "Serveur introuvable. Vérifiez l'adresse et que les deux PC sont sur le même réseau." } },
            { "ce_noshare", new[] { "No active share on that PC. Start sharing on the server first.", "Aucun partage actif sur ce PC. Démarrez d'abord le partage sur le serveur." } },
            { "ce_busy", new[] { "Someone is already connected to that server.", "Quelqu'un est déjà connecté à ce serveur." } },
            { "ce_1219", new[] { "This PC already has another connection to that server. Run \"net use * /delete\" in a terminal and try again.", "Ce PC a déjà une autre connexion vers ce serveur. Lancez « net use * /delete » dans un terminal puis réessayez." } },
            { "ce_locked", new[] { "Too many wrong attempts, the account is locked. Restart sharing on the server.", "Trop d'essais ratés, le compte est verrouillé. Relancez le partage sur le serveur." } },
            { "ce_letter", new[] { "That drive letter is already in use. Try again.", "Cette lettre de lecteur est déjà prise. Réessayez." } },
            { "ce_other", new[] { "Connection failed (Windows error {0}).", "Échec de la connexion (erreur Windows {0})." } },

            { "tray_connected_title", new[] { "PontLAN connected - drive {0}:", "PontLAN connecté - lecteur {0}:" } },
            { "tray_connected_text", new[] { "Access denied on a folder? Right-click it > Show more options > Open with administrator access.", "Accès refusé sur un dossier ? Clic droit > Afficher plus d'options > Ouvrir avec l'accès administrateur." } },
            { "tray_admin_title", new[] { "PontLAN - administrator access", "PontLAN - accès administrateur" } },
            { "tray_admin_text", new[] { "Drive {0}: now has administrator rights on the server.", "Le lecteur {0}: a maintenant les droits administrateur sur le serveur." } },

            { "adm_title", new[] { "PontLAN - Administrator access", "PontLAN - Accès administrateur" } },
            { "adm_warn", new[] { "While connected, this PC will have full administrator rights over the server's files.", "Pendant la connexion, ce PC aura tous les droits administrateur sur les fichiers du serveur." } },
            { "adm_account", new[] { "Server administrator account (name or Microsoft e-mail)", "Compte administrateur du serveur (nom ou e-mail Microsoft)" } },
            { "adm_password", new[] { "Password (not the PIN)", "Mot de passe (pas le code PIN)" } },
            { "adm_ok", new[] { "Unlock", "Déverrouiller" } },
            { "adm_cancel", new[] { "Cancel", "Annuler" } },
        };

        public static string T(string key)
        {
            string[] v;
            if (key != null && Map.TryGetValue(key, out v)) return Fr ? v[1] : v[0];
            return key ?? "";
        }

        public static string F(string key, params object[] args)
        {
            return string.Format(T(key), args);
        }

        public static string Code
        {
            get { return Fr ? "fr" : "en"; }
        }

        public static void Load(string forced)
        {
            string lang = forced;
            if (lang == null)
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RegKey))
                    {
                        if (k != null) lang = k.GetValue("Language") as string;
                    }
                }
                catch { }
            }
            if (lang == null) lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            Fr = string.Equals(lang, "fr", StringComparison.OrdinalIgnoreCase);
        }

        public static void Set(bool fr)
        {
            Fr = fr;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RegKey))
                {
                    k.SetValue("Language", Code, RegistryValueKind.String);
                }
            }
            catch { }
        }

        public static System.Windows.Forms.Control NewPicker(Action changed)
        {
            return new LangPicker(changed);
        }
    }

    class HotspotInfo
    {
        public string Ssid, Passphrase, Band, OldBand, OldAuth, Auth, Error;
        public bool StartedByUs, Fallback, SixGhz;
    }

    static class Hotspot
    {
        const string Prelude = @"
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$opM = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
$actM = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction' } | Select-Object -First 1
function AwaitOp($op, $type) { $t = $opM.MakeGenericMethod($type).Invoke($null, @($op)); $t.Wait(-1) | Out-Null; $t.Result }
function AwaitAct($act) { $t = $actM.Invoke($null, @($act)); $t.Wait(-1) | Out-Null }
$null = [Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]
$null = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]
$null = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringOperationResult,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]
$cp = [Windows.Networking.Connectivity.NetworkInformation]::GetInternetConnectionProfile()
if (-not $cp) { 'ERR=noprofile'; exit }
$tm = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager]::CreateFromConnectionProfile($cp)
";

        const string StartScript = @"
$want = {BAND}
$cfg = $tm.GetCurrentAccessPointConfiguration()
$oldBand = ''
$oldAuth = ''
try { $oldBand = [string][int]$cfg.Band } catch { }
try { $oldAuth = [string][int]$cfg.AuthenticationKind } catch { }
'OLDBAND=' + $oldBand
'OLDAUTH=' + $oldAuth
function TryBand($b) {
    try {
        $c = $tm.GetCurrentAccessPointConfiguration()
        if (-not $c.IsBandSupported($b)) { return $false }
        $c.Band = $b
        if ($b -eq 3) { try { $c.AuthenticationKind = 2 } catch { } }
        AwaitAct ($tm.ConfigureAccessPointAsync($c))
        return $true
    } catch { return $false }
}
function RestoreAuth() {
    try {
        $c = $tm.GetCurrentAccessPointConfiguration()
        $c.Band = 2
        if ($oldAuth -ne '') { $c.AuthenticationKind = [int]$oldAuth }
        AwaitAct ($tm.ConfigureAccessPointAsync($c))
    } catch { }
}
$resultType = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringOperationResult]
if ([int]$tm.TetheringOperationalState -eq 1) {
    'STARTED=0'
} else {
    $used = 0
    if ($want -eq 3) { if (TryBand 3) { $used = 3 } else { 'FALLBACK=1' } }
    if ($used -eq 0) { if (TryBand 2) { $used = 2 } }
    $r = AwaitOp ($tm.StartTetheringAsync()) $resultType
    if ([int]$r.Status -ne 0 -and $used -eq 3) {
        'FALLBACK=1'
        RestoreAuth
        $r = AwaitOp ($tm.StartTetheringAsync()) $resultType
    }
    if ([int]$r.Status -ne 0) { 'ERR=' + $r.Status + ' ' + $r.AdditionalErrorMessage; exit }
    'STARTED=1'
}
$cfg = $tm.GetCurrentAccessPointConfiguration()
'SSID=' + $cfg.Ssid
'PASS=' + $cfg.Passphrase
try { 'BAND=' + [int]$cfg.Band } catch { 'BAND=0' }
try { 'AUTH=' + [int]$cfg.AuthenticationKind } catch { 'AUTH=0' }
";

        const string StopScript = @"
if ([int]$tm.TetheringOperationalState -eq 1) { $null = AwaitOp ($tm.StopTetheringAsync()) ([Windows.Networking.NetworkOperators.NetworkOperatorTetheringOperationResult]) }
$old = '{OLDBAND}'
$oldAuth = '{OLDAUTH}'
if ($old -ne '') {
    try {
        $cfg = $tm.GetCurrentAccessPointConfiguration()
        $cfg.Band = [int]$old
        if ($oldAuth -ne '') { try { $cfg.AuthenticationKind = [int]$oldAuth } catch { } }
        AwaitAct ($tm.ConfigureAccessPointAsync($cfg))
    } catch { }
}
'STOPPED=1'
";

        static Dictionary<string, string> Run(string script)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string output = "";
            string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var worker = new Thread(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded)
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = Encoding.UTF8
                    };
                    using (var p = Process.Start(psi))
                    {
                        output = p.StandardOutput.ReadToEnd();
                        string err = p.StandardError.ReadToEnd();
                        p.WaitForExit(60000);
                        if (!output.Contains("=") && err.Trim().Length > 0) output = "ERR=" + err.Trim().Split('\n')[0];
                    }
                }
                catch (Exception ex)
                {
                    output = "ERR=" + ex.Message;
                }
            });
            worker.IsBackground = true;
            worker.Start();
            while (worker.IsAlive)
            {
                Application.DoEvents();
                Thread.Sleep(50);
            }
            Log.Write("Hotspot script: " + string.Join(" | ", output.Split('\n').Select(x => x.Trim('\r', ' ')).Where(x => x.Length > 0).Select(x => x.StartsWith("PASS=") ? "PASS=(hidden)" : x).ToArray()));
            foreach (var raw in output.Split('\n'))
            {
                string line = raw.Trim('\r', ' ');
                int i = line.IndexOf('=');
                if (i > 0 && !result.ContainsKey(line.Substring(0, i))) result[line.Substring(0, i)] = line.Substring(i + 1);
            }
            return result;
        }

        static string BandName(string band)
        {
            switch (band)
            {
                case "1": return "2.4 GHz";
                case "2": return "5 GHz";
                case "3": return "6 GHz";
                default: return "auto";
            }
        }

        public static HotspotInfo Start(bool sixGhz)
        {
            var r = Run("[Console]::OutputEncoding = [Text.Encoding]::UTF8\n" + Prelude + StartScript.Replace("{BAND}", sixGhz ? "3" : "2"));
            var info = new HotspotInfo();
            string v;
            if (r.TryGetValue("ERR", out v))
            {
                info.Error = v == "noprofile" ? L.T("hs_noprofile") : L.F("hs_failed", v);
                return info;
            }
            if (!r.TryGetValue("SSID", out info.Ssid))
            {
                info.Error = L.F("hs_error", "?");
                return info;
            }
            r.TryGetValue("PASS", out info.Passphrase);
            string band = r.TryGetValue("BAND", out v) ? v : "0";
            info.Band = BandName(band);
            info.SixGhz = band == "3";
            info.OldBand = r.TryGetValue("OLDBAND", out v) ? v : "";
            info.OldAuth = r.TryGetValue("OLDAUTH", out v) ? v : "";
            info.Fallback = r.ContainsKey("FALLBACK");
            info.Auth = r.TryGetValue("AUTH", out v) ? v : "0";
            info.StartedByUs = r.TryGetValue("STARTED", out v) && v == "1";
            return info;
        }

        public static void Stop(HotspotInfo info)
        {
            int dummy;
            string band = info != null && info.StartedByUs && int.TryParse(info.OldBand ?? "", out dummy) ? info.OldBand : "";
            string auth = info != null && info.StartedByUs && int.TryParse(info.OldAuth ?? "", out dummy) ? info.OldAuth : "";
            Run(Prelude + StopScript.Replace("{OLDBAND}", band).Replace("{OLDAUTH}", auth));
        }

        public static bool LoadSixGhz()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\PontLAN"))
                {
                    return k != null && (k.GetValue("HotspotBand") as string) == "6";
                }
            }
            catch { return false; }
        }

        public static void SaveSixGhz(bool six)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\PontLAN"))
                {
                    k.SetValue("HotspotBand", six ? "6" : "5", RegistryValueKind.String);
                }
            }
            catch { }
        }
    }

    static class Ui
    {
        public static void Setup(Form f, int w, int h)
        {
            f.SuspendLayout();
            f.AutoScaleDimensions = new SizeF(96F, 96F);
            f.AutoScaleMode = AutoScaleMode.Dpi;
            f.ClientSize = new Size(w, h);
            f.StartPosition = FormStartPosition.CenterScreen;
            f.FormBorderStyle = FormBorderStyle.FixedSingle;
            f.MaximizeBox = false;
            f.Font = Theme.Ui(9.75f);
            try { f.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            f.HandleCreated += delegate { Theme.TitleBar(f); };
        }

        public static void AddLanguage(Form f, int x, Action changed)
        {
            Add(f, L.NewPicker(changed), x, 24, 152, 34);
        }

        public static void Done(Form f)
        {
            f.ResumeLayout(false);
            f.PerformLayout();
            Theme.Apply(f);
        }

        public static T Add<T>(Control parent, T c, int x, int y, int w, int h) where T : Control
        {
            c.SetBounds(x, y, w, h);
            parent.Controls.Add(c);
            return c;
        }

        public static void Pump(int ms)
        {
            var until = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < until)
            {
                Application.DoEvents();
                Thread.Sleep(30);
            }
        }

        public static void Info(IWin32Window owner, string text, MessageBoxIcon icon)
        {
            MessageBox.Show(owner, text, "PontLAN", MessageBoxButtons.OK, icon);
        }
    }

    enum InfoKind { Neutral, Info, Success, Warning, Error }

    enum ButtonKind { Standard, Primary, Danger }

    static class Glyphs
    {
        public const string Share = "\uE72D";
        public const string MapDrive = "\uE8CE";
        public const string Folder = "\uE8B7";
        public const string FolderOpen = "\uE838";
        public const string Wifi = "\uE701";
        public const string Shield = "\uE83D";
        public const string Copy = "\uE8C8";
        public const string Globe = "\uE774";
        public const string Play = "\uE768";
        public const string Stop = "\uE71A";
        public const string Info = "\uE946";
        public const string Warning = "\uE7BA";
        public const string Error = "\uE783";
        public const string Completed = "\uE930";
        public const string Sync = "\uE895";
        public const string Link = "\uE71B";
        public const string Key = "\uE8D7";
    }

    static class Theme
    {
        public static bool Dark;
        public static Color Bg, Card, Border, Text, SubText, Accent, AccentHover, AccentPressed, OnAccent;
        public static Color Field, FieldBorder, Control, ControlHover, ControlPressed, DisabledBg, DisabledText;
        public static Color Success, SuccessBg, Danger, DangerBg, DangerHover, Warning, WarningBg, InfoBg, Well;
        public static string UiFontName = "Segoe UI", SemiboldFontName, MonoFontName = "Consolas", IconFontName;
        static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static void Init()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var col = new InstalledFontCollection())
                {
                    foreach (var f in col.Families) names.Add(f.Name);
                }
            }
            catch { }
            UiFontName = names.Contains("Segoe UI") ? "Segoe UI" : SystemFonts.MessageBoxFont.FontFamily.Name;
            SemiboldFontName = names.Contains("Segoe UI Semibold") ? "Segoe UI Semibold" : null;
            if (names.Contains("Cascadia Mono")) MonoFontName = "Cascadia Mono";
            else if (names.Contains("Consolas")) MonoFontName = "Consolas";
            else MonoFontName = FontFamily.GenericMonospace.Name;
            if (names.Contains("Segoe Fluent Icons")) IconFontName = "Segoe Fluent Icons";
            else if (names.Contains("Segoe MDL2 Assets")) IconFontName = "Segoe MDL2 Assets";
            else IconFontName = null;
            SetDark(ReadSystemDark());
        }

        public static bool ReadSystemDark()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    if (v is int) return (int)v == 0;
                }
            }
            catch { }
            return false;
        }

        static Color Hex(int rgb)
        {
            return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }

        public static void SetDark(bool dark)
        {
            Dark = dark;
            if (dark)
            {
                Bg = Hex(0x202020); Card = Hex(0x2B2B2B); Border = Hex(0x3A3A3A); Text = Hex(0xFFFFFF); SubText = Hex(0xC5C5C5);
                Accent = Hex(0x60CDFF); AccentHover = Hex(0x5ABCEB); AccentPressed = Hex(0x52A9D3); OnAccent = Hex(0x000000);
                Field = Hex(0x2D2D2D); FieldBorder = Hex(0x444444); Control = Hex(0x323232); ControlHover = Hex(0x3A3A3A); ControlPressed = Hex(0x2A2A2A);
                DisabledBg = Hex(0x2A2A2A); DisabledText = Hex(0x7A7A7A);
                Success = Hex(0x6CCB5F); SuccessBg = Hex(0x393D1B); Danger = Hex(0xFF99A4); DangerBg = Hex(0x442726); DangerHover = Hex(0x55302F);
                Warning = Hex(0xFCE100); WarningBg = Hex(0x433519); InfoBg = Hex(0x1F2D38); Well = Hex(0x1F1F1F);
            }
            else
            {
                Bg = Hex(0xF3F3F3); Card = Hex(0xFFFFFF); Border = Hex(0xE3E3E3); Text = Hex(0x1B1B1B); SubText = Hex(0x5F5F5F);
                Accent = Hex(0x005FB8); AccentHover = Hex(0x1A6FC0); AccentPressed = Hex(0x3380C6); OnAccent = Hex(0xFFFFFF);
                Field = Hex(0xFFFFFF); FieldBorder = Hex(0xCFCFCF); Control = Hex(0xFBFBFB); ControlHover = Hex(0xF3F3F3); ControlPressed = Hex(0xEDEDED);
                DisabledBg = Hex(0xF0F0F0); DisabledText = Hex(0xA3A3A3);
                Success = Hex(0x0F7B0F); SuccessBg = Hex(0xDFF6DD); Danger = Hex(0xC42B1C); DangerBg = Hex(0xFDE7E9); DangerHover = Hex(0xFAD5D8);
                Warning = Hex(0x9D5D00); WarningBg = Hex(0xFFF4CE); InfoBg = Hex(0xEAF2FB); Well = Hex(0xF5F5F5);
            }
        }

        static Font Cached(string key, Func<Font> make)
        {
            Font f;
            if (!Fonts.TryGetValue(key, out f))
            {
                f = make();
                Fonts[key] = f;
            }
            return f;
        }

        public static Font Ui(float size)
        {
            return Cached("ui" + size, () => new Font(UiFontName, size));
        }

        public static Font Semibold(float size)
        {
            return Cached("sb" + size, () => SemiboldFontName != null ? new Font(SemiboldFontName, size) : new Font(UiFontName, size, FontStyle.Bold));
        }

        public static Font Mono(float size, bool bold)
        {
            return Cached("mo" + size + bold, () => new Font(MonoFontName, size, bold ? FontStyle.Bold : FontStyle.Regular));
        }

        public static Font Icons(float size)
        {
            if (IconFontName == null) return null;
            return Cached("ic" + size, () => new Font(IconFontName, size));
        }

        public static float ZoomOf(System.Windows.Forms.Control c)
        {
            var f = c.FindForm() as ZoomForm;
            return f == null ? 1f : f.Zoom;
        }

        public static float SnapZoom(float z)
        {
            return (float)Math.Round(z * 20f) / 20f;
        }

        public static float FontZoom(System.Windows.Forms.Control c)
        {
            return SnapZoom(ZoomOf(c));
        }

        public static Font Scaled(Font f, float z)
        {
            if (f == null || Math.Abs(z - 1f) < 0.001f) return f;
            return Cached("sc" + f.Name + "|" + f.SizeInPoints + "|" + (int)f.Style + "@" + z, () => new Font(f.FontFamily, f.SizeInPoints * z, f.Style, GraphicsUnit.Point));
        }

        public static float Scale(Graphics g, System.Windows.Forms.Control c)
        {
            return g.DpiX / 96f * ZoomOf(c);
        }

        public static float Scale(System.Windows.Forms.Control c)
        {
            using (var g = c.CreateGraphics()) return g.DpiX / 96f * ZoomOf(c);
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color fill, Color border)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(r, radius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (border != Color.Empty)
                {
                    using (var pen = new Pen(border, 1f)) g.DrawPath(pen, path);
                }
            }
        }

        public static Color Surface(System.Windows.Forms.Control c)
        {
            for (var p = c.Parent; p != null; p = p.Parent)
            {
                if (p is CardPanel) return Card;
                if (p is Form) return Bg;
            }
            return Bg;
        }

        public static void TitleBar(Form f)
        {
            if (!f.IsHandleCreated) return;
            try
            {
                int on = Dark ? 1 : 0;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
                int caption = Bg.R | (Bg.G << 8) | (Bg.B << 16);
                DwmSetWindowAttribute(f.Handle, 35, ref caption, 4);
                int text = Text.R | (Text.G << 8) | (Text.B << 16);
                DwmSetWindowAttribute(f.Handle, 36, ref text, 4);
            }
            catch { }
        }

        public static void Apply(System.Windows.Forms.Control c)
        {
            if (c is Form)
            {
                c.BackColor = Bg;
                c.ForeColor = Text;
                TitleBar((Form)c);
            }
            else if (c is TextBox || c is ComboBox)
            {
                c.BackColor = Field;
                c.ForeColor = Text;
            }
            else if (c is Label)
            {
                c.BackColor = Surface(c);
                string tag = c.Tag as string;
                c.ForeColor = tag == "sub" ? SubText : tag == "accent" ? Accent : tag == "danger" ? Danger : Text;
            }
            else if (c is CardPanel)
            {
                c.BackColor = Card;
            }
            else if (c is FieldBox)
            {
                c.BackColor = Field;
            }
            foreach (System.Windows.Forms.Control child in c.Controls) Apply(child);
            c.Invalidate();
        }

        public static void Draw(Graphics g, string text, Font font, Rectangle r, Color fore, Color back, TextFormatFlags flags)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            TextRenderer.DrawText(g, text, font, r, fore, back, flags | TextFormatFlags.NoPadding);
        }
    }

    class CardPanel : Panel
    {
        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = Theme.Scale(g, this);
            g.Clear(Theme.Surface(this));
            Theme.FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8 * s, Theme.Card, Theme.Border);
        }
    }

    class FluentButton : System.Windows.Forms.Control, IButtonControl
    {
        public ButtonKind Kind;
        public string Glyph;
        bool hover, pressed, isDefault;
        DialogResult result;

        public FluentButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
        }

        public DialogResult DialogResult
        {
            get { return result; }
            set { result = value; }
        }

        public void NotifyDefault(bool value)
        {
            isDefault = value;
            Invalidate();
        }

        public void PerformClick()
        {
            if (Enabled && Visible) OnClick(EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (result != DialogResult.None)
            {
                var f = FindForm();
                if (f != null) f.DialogResult = result;
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                PerformClick();
                e.Handled = true;
            }
            base.OnKeyUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = Theme.Scale(g, this);
            g.Clear(Theme.Surface(this));
            Color bg, fg, border;
            if (!Enabled)
            {
                bg = Theme.DisabledBg;
                fg = Theme.DisabledText;
                border = Theme.Border;
            }
            else if (Kind == ButtonKind.Primary)
            {
                bg = pressed ? Theme.AccentPressed : hover ? Theme.AccentHover : Theme.Accent;
                fg = Theme.OnAccent;
                border = bg;
            }
            else if (Kind == ButtonKind.Danger)
            {
                bg = pressed || hover ? Theme.DangerHover : Theme.DangerBg;
                fg = Theme.Danger;
                border = Color.FromArgb(90, Theme.Danger);
            }
            else
            {
                bg = pressed ? Theme.ControlPressed : hover ? Theme.ControlHover : Theme.Control;
                fg = Theme.Text;
                border = isDefault ? Theme.Accent : Theme.Border;
            }
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, r, 5 * s, bg, border);
            if (Focused && ShowFocusCues)
            {
                using (var path = Theme.Round(new RectangleF(2 * s, 2 * s, Width - 4 * s - 1, Height - 4 * s - 1), 4 * s))
                using (var pen = new Pen(Kind == ButtonKind.Primary ? Theme.OnAccent : Theme.Text, 1.5f * s))
                {
                    g.DrawPath(pen, path);
                }
            }
            Font icon = string.IsNullOrEmpty(Glyph) ? null : Theme.Icons(Font.SizeInPoints * 1.1f);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            Size ts = TextRenderer.MeasureText(g, Text ?? "", Font, Size.Empty, flags);
            int iw = 0;
            if (icon != null) iw = TextRenderer.MeasureText(g, Glyph, icon, Size.Empty, flags).Width + (int)(8 * s);
            int x = Math.Max((int)(8 * s), (Width - ts.Width - iw) / 2);
            if (icon != null) Theme.Draw(g, Glyph, icon, new Rectangle(x, 0, iw, Height), fg, bg, flags);
            Theme.Draw(g, Text, Font, new Rectangle(x + iw, 0, Math.Min(ts.Width + 4, Width - x - iw), Height), fg, bg, flags | TextFormatFlags.EndEllipsis);
        }
    }

    class Tile : System.Windows.Forms.Control
    {
        public string Glyph, Title, Description;
        bool hover, pressed;

        public Tile()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Focus(); Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty);
            base.OnKeyUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float fz = Theme.FontZoom(this);
            float s = Theme.Scale(g, this);
            g.Clear(Theme.Surface(this));
            Color bg = pressed ? Theme.ControlPressed : hover ? Theme.ControlHover : Theme.Card;
            Color border = hover || Focused ? Theme.Accent : Theme.Border;
            Theme.FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8 * s, bg, border);
            int pad = (int)(20 * s);
            var badge = new RectangleF(pad, pad, 44 * s, 44 * s);
            Theme.FillRound(g, badge, 8 * s, Theme.Accent, Color.Empty);
            Theme.Draw(g, Glyph, Theme.Icons(18f * fz), Rectangle.Round(badge), Theme.OnAccent, Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            int y = (int)(pad + 58 * s);
            Theme.Draw(g, Title, Theme.Semibold(12.5f * fz), new Rectangle(pad, y, Width - 2 * pad, (int)(26 * s)), Theme.Text, bg, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            Theme.Draw(g, Description, Theme.Ui(9.5f * fz), new Rectangle(pad, y + (int)(30 * s), Width - 2 * pad, Height - y - (int)(30 * s) - pad / 2), Theme.SubText, bg, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
        }
    }

    class Toggle : System.Windows.Forms.Control
    {
        public string Description;
        public event EventHandler CheckedChanged;
        bool isOn, hover;

        public Toggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
        }

        public bool Checked
        {
            get { return isOn; }
            set
            {
                if (isOn == value) return;
                isOn = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            if (Enabled) Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && Enabled) Checked = !Checked;
            base.OnKeyUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float fz = Theme.FontZoom(this);
            float s = Theme.Scale(g, this);
            Color surface = Theme.Surface(this);
            g.Clear(surface);
            float w = 40 * s, h = 20 * s;
            var track = new RectangleF(Width - w - 2 * s, 2 * s, w, h);
            Color fg = Enabled ? Theme.Text : Theme.DisabledText;
            if (isOn)
            {
                Color fill = Enabled ? (hover ? Theme.AccentHover : Theme.Accent) : Theme.DisabledText;
                Theme.FillRound(g, track, h / 2, fill, Color.Empty);
                float k = (hover ? 14 : 12) * s;
                using (var b = new SolidBrush(Enabled ? Theme.OnAccent : Theme.DisabledBg))
                {
                    g.FillEllipse(b, track.Right - h / 2 - k / 2, track.Y + (h - k) / 2, k, k);
                }
            }
            else
            {
                Theme.FillRound(g, track, h / 2, hover ? Theme.ControlHover : surface, Enabled ? Theme.SubText : Theme.DisabledText);
                float k = (hover ? 12 : 10) * s;
                using (var b = new SolidBrush(Enabled ? Theme.SubText : Theme.DisabledText))
                {
                    g.FillEllipse(b, track.X + h / 2 - k / 2, track.Y + (h - k) / 2, k, k);
                }
            }
            if (Focused && ShowFocusCues)
            {
                using (var path = Theme.Round(RectangleF.Inflate(track, 3 * s, 3 * s), h / 2 + 3 * s))
                using (var pen = new Pen(Theme.Text, 1.5f * s))
                {
                    g.DrawPath(pen, path);
                }
            }
            int textW = (int)(Width - w - 16 * s);
            Theme.Draw(g, Text, Theme.Semibold(10f * fz), new Rectangle(0, 0, textW, (int)(22 * s)), fg, surface, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            Theme.Draw(g, Description, Theme.Ui(9f * fz), new Rectangle(0, (int)(22 * s), textW, Height - (int)(22 * s)), Enabled ? Theme.SubText : Theme.DisabledText, surface, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
        }
    }

    class FieldBox : Panel
    {
        public readonly TextBox Box = new TextBox();

        public FieldBox(Font font)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Box.BorderStyle = BorderStyle.None;
            Box.Font = font;
            Controls.Add(Box);
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Box.EnabledChanged += delegate { Invalidate(); };
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Box.Focus();
            base.OnMouseDown(e);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int pad = (int)(10 * Theme.Scale(this));
            Box.SetBounds(pad, Math.Max(0, (Height - Box.Height) / 2), Math.Max(10, Width - 2 * pad), Box.Height);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = Theme.Scale(g, this);
            g.Clear(Theme.Surface(this));
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, r, 5 * s, Theme.Field, Theme.FieldBorder);
            bool focus = Box.Focused;
            float lh = focus ? 2 * s : 1 * s;
            g.SmoothingMode = SmoothingMode.None;
            using (var b = new SolidBrush(focus ? Theme.Accent : Theme.SubText))
            {
                g.FillRectangle(b, 4 * s, Height - lh - 0.5f, Width - 8 * s, lh);
            }
        }
    }

    class Segmented : System.Windows.Forms.Control
    {
        public string[] Items = new string[0];
        public event EventHandler SelectedIndexChanged;
        int selected;

        public Segmented()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
        }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (value < 0 || value >= Items.Length || value == selected) return;
                selected = value;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            Focus();
            if (Enabled && Items.Length > 0) SelectedIndex = Math.Min(Items.Length - 1, Math.Max(0, e.X * Items.Length / Math.Max(1, Width)));
            base.OnMouseUp(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (Enabled && e.KeyCode == Keys.Left) SelectedIndex = selected - 1;
            if (Enabled && e.KeyCode == Keys.Right) SelectedIndex = selected + 1;
            base.OnKeyUp(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = Theme.Scale(g, this);
            g.Clear(Theme.Surface(this));
            Theme.FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 5 * s, Enabled ? Theme.Control : Theme.DisabledBg, Focused && ShowFocusCues ? Theme.Text : Theme.Border);
            if (Items.Length == 0) return;
            float w = (Width - 6 * s) / Items.Length;
            for (int i = 0; i < Items.Length; i++)
            {
                var r = new RectangleF(3 * s + i * w, 3 * s, w, Height - 6 * s);
                Color bg = Enabled ? Theme.Control : Theme.DisabledBg;
                Color fg = Enabled ? Theme.Text : Theme.DisabledText;
                if (i == selected)
                {
                    bg = Enabled ? Theme.Accent : Theme.DisabledText;
                    fg = Enabled ? Theme.OnAccent : Theme.DisabledBg;
                    Theme.FillRound(g, r, 4 * s, bg, Color.Empty);
                }
                Theme.Draw(g, Items[i], Font, Rectangle.Round(r), fg, bg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }
    }

    class CodeDisplay : System.Windows.Forms.Control
    {
        string code = "";
        bool dim;

        public CodeDisplay()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public string Code
        {
            get { return code; }
            set { code = value ?? ""; Invalidate(); }
        }

        public bool Dim
        {
            get { return dim; }
            set { dim = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float fz = Theme.FontZoom(this);
            float s = Theme.Scale(g, this);
            g.Clear(Theme.Surface(this));
            string[] groups = code.Length > 0 ? code.Split('-') : new[] { "····", "····", "····" };
            float gap = 10 * s;
            float w = (Width - gap * (groups.Length - 1)) / groups.Length;
            Color fg = code.Length == 0 || dim ? Theme.SubText : Theme.Text;
            for (int i = 0; i < groups.Length; i++)
            {
                var r = new RectangleF(i * (w + gap), 0.5f, w - 1, Height - 1.5f);
                Theme.FillRound(g, r, 6 * s, Theme.Well, Theme.Border);
                Theme.Draw(g, groups[i], Theme.Mono(22f * fz, true), Rectangle.Round(r), fg, Theme.Well, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                if (dim && code.Length > 0)
                {
                    using (var pen = new Pen(Theme.SubText, 1.5f * s))
                    {
                        g.DrawLine(pen, r.X + 12 * s, r.Y + r.Height / 2, r.Right - 12 * s, r.Y + r.Height / 2);
                    }
                }
            }
        }
    }

    class ProgressLine : System.Windows.Forms.Control
    {
        float value = -1;

        public ProgressLine()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public float Value
        {
            get { return value; }
            set { this.value = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = Theme.Scale(g, this);
            g.Clear(Theme.Surface(this));
            if (value < 0) return;
            float h = Math.Min(Height, 4 * s);
            float y = (Height - h) / 2;
            Theme.FillRound(g, new RectangleF(0, y, Width, h), h / 2, Theme.Border, Color.Empty);
            float w = Math.Max(h, Width * Math.Min(1f, value));
            Theme.FillRound(g, new RectangleF(0, y, w, h), h / 2, Theme.Accent, Color.Empty);
        }
    }

    class InfoBar : System.Windows.Forms.Control
    {
        InfoKind kind;

        public InfoBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public InfoKind Kind
        {
            get { return kind; }
            set { kind = value; Invalidate(); }
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float fz = Theme.FontZoom(this);
            float s = Theme.Scale(g, this);
            g.Clear(Theme.Surface(this));
            Color bg, icon;
            string glyph;
            switch (kind)
            {
                case InfoKind.Info: bg = Theme.InfoBg; icon = Theme.Accent; glyph = Glyphs.Sync; break;
                case InfoKind.Success: bg = Theme.SuccessBg; icon = Theme.Success; glyph = Glyphs.Completed; break;
                case InfoKind.Warning: bg = Theme.WarningBg; icon = Theme.Warning; glyph = Glyphs.Warning; break;
                case InfoKind.Error: bg = Theme.DangerBg; icon = Theme.Danger; glyph = Glyphs.Shield; break;
                default: bg = Theme.Card; icon = Theme.SubText; glyph = Glyphs.Info; break;
            }
            Theme.FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8 * s, bg, Theme.Border);
            int pad = (int)(14 * s);
            int ix = pad, iw = (int)(22 * s);
            Theme.Draw(g, glyph, Theme.Icons(13f * fz), new Rectangle(ix, pad, iw, (int)(22 * s)), icon, bg, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine);
            int tx = Theme.IconFontName != null ? ix + iw + (int)(8 * s) : pad;
            int tw = Width - tx - pad;
            string all = Text ?? "";
            int nl = all.IndexOf('\n');
            string title = nl >= 0 ? all.Substring(0, nl) : all;
            string body = nl >= 0 ? all.Substring(nl + 1) : "";
            var tf = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak;
            Size th = TextRenderer.MeasureText(g, title, Theme.Semibold(10f * fz), new Size(tw, 1000), tf | TextFormatFlags.NoPadding);
            Theme.Draw(g, title, Theme.Semibold(10f * fz), new Rectangle(tx, pad, tw, th.Height), Theme.Text, bg, tf);
            Theme.Draw(g, body, Theme.Ui(9.5f * fz), new Rectangle(tx, pad + th.Height + (int)(4 * s), tw, Height - pad - th.Height - (int)(8 * s)), Theme.Text, bg, tf | TextFormatFlags.EndEllipsis);
        }
    }

    class Chip : System.Windows.Forms.Control
    {
        public InfoKind Kind;

        public Chip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public int Measure()
        {
            float fz = Theme.FontZoom(this);
            using (var g = CreateGraphics())
            {
                return TextRenderer.MeasureText(g, Text ?? "", Theme.Semibold(8.5f * fz), Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + (int)(20 * Theme.Scale(g, this));
            }
        }

        public static void Colors(InfoKind kind, out Color bg, out Color fg)
        {
            switch (kind)
            {
                case InfoKind.Success: bg = Theme.SuccessBg; fg = Theme.Success; break;
                case InfoKind.Info: bg = Theme.InfoBg; fg = Theme.Accent; break;
                case InfoKind.Warning: bg = Theme.WarningBg; fg = Theme.Warning; break;
                case InfoKind.Error: bg = Theme.DangerBg; fg = Theme.Danger; break;
                default: bg = Theme.Control; fg = Theme.SubText; break;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float fz = Theme.FontZoom(this);
            g.Clear(Theme.Surface(this));
            Color bg, fg;
            Colors(Kind, out bg, out fg);
            Theme.FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), (Height - 1) / 2f, bg, Color.Empty);
            Theme.Draw(g, Text, Theme.Semibold(8.5f * fz), ClientRectangle, fg, bg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    class AddressList : System.Windows.Forms.Control
    {
        List<string[]> items = new List<string[]>();
        public string EmptyText = "";
        int hoverRow = -1;
        readonly ToolTip tip = new ToolTip();

        public AddressList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public List<string[]> Items
        {
            get { return items; }
            set { items = value ?? new List<string[]>(); hoverRow = -1; Invalidate(); }
        }

        int RowHeight
        {
            get { return (int)(36 * Theme.Scale(this)); }
        }

        int RowAt(int y)
        {
            int r = y / Math.Max(1, RowHeight);
            return r >= 0 && r < items.Count ? r : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int r = RowAt(e.Y);
            Cursor = r >= 0 ? Cursors.Hand : Cursors.Default;
            if (r != hoverRow) { hoverRow = r; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hoverRow = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int r = RowAt(e.Y);
            if (r >= 0)
            {
                try
                {
                    Clipboard.SetText(items[r][0]);
                    tip.Show(L.T("copied"), this, e.X + 12, e.Y - 8, 1200);
                }
                catch { }
            }
            base.OnMouseClick(e);
        }

        static InfoKind KindOf(string key)
        {
            if (key == "kind_direct") return InfoKind.Success;
            if (key == "kind_hotspot") return InfoKind.Info;
            return InfoKind.Neutral;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float fz = Theme.FontZoom(this);
            float s = Theme.Scale(g, this);
            Color surface = Theme.Surface(this);
            g.Clear(surface);
            if (items.Count == 0)
            {
                Theme.Draw(g, EmptyText, Theme.Ui(9.5f * fz), ClientRectangle, Theme.SubText, surface, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                return;
            }
            int rh = RowHeight;
            for (int i = 0; i < items.Count && (i + 1) * rh <= Height + 2; i++)
            {
                var r = new RectangleF(0.5f, i * rh + 1, Width - 1.5f, rh - 4);
                Color bg = i == hoverRow ? Theme.ControlHover : Theme.Well;
                Theme.FillRound(g, r, 5 * s, bg, Theme.Border);
                int pad = (int)(12 * s);
                Theme.Draw(g, items[i][0], Theme.Mono(11f * fz, false), new Rectangle(pad, (int)r.Y, Width / 2, (int)r.Height), Theme.Text, bg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                string label = L.T(items[i][1]);
                Color cb, cf;
                Chip.Colors(KindOf(items[i][1]), out cb, out cf);
                var font = Theme.Semibold(8.5f * fz);
                int cw = TextRenderer.MeasureText(g, label, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + (int)(18 * s);
                int copyW = Theme.IconFontName != null ? (int)(26 * s) : 0;
                var chip = new RectangleF(Width - pad - copyW - cw, r.Y + (r.Height - 22 * s) / 2, cw, 22 * s);
                Theme.FillRound(g, chip, 11 * s, cb, Color.Empty);
                Theme.Draw(g, label, font, Rectangle.Round(chip), cf, cb, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                if (copyW > 0)
                {
                    Theme.Draw(g, Glyphs.Copy, Theme.Icons(10f * fz), new Rectangle(Width - pad - copyW + (int)(8 * s), (int)r.Y, copyW, (int)r.Height), i == hoverRow ? Theme.Accent : Theme.SubText, bg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                }
            }
        }
    }

    class ThemedColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return Theme.ControlHover; } }
        public override Color MenuItemBorder { get { return Theme.ControlHover; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
        public override Color CheckBackground { get { return Theme.Card; } }
        public override Color CheckSelectedBackground { get { return Theme.ControlHover; } }
        public override Color CheckPressedBackground { get { return Theme.ControlHover; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Border; } }
    }

    class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        public ThemedMenuRenderer() : base(new ThemedColors())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.ToolStrip.BackColor = Theme.Card;
            base.OnRenderToolStripBackground(e);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.DisabledText;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Font f = Theme.Icons(10f) ?? Theme.Ui(10f);
            string mark = Theme.IconFontName != null ? "\uE73E" : "\u2713";
            TextRenderer.DrawText(e.Graphics, mark, f, e.ImageRectangle, Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    class LangPicker : FluentButton
    {
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly Action changed;

        public LangPicker(Action changed)
        {
            this.changed = changed;
            Glyph = Glyphs.Globe;
            menu.Renderer = new ThemedMenuRenderer();
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = true;
            AddItem("English", false);
            AddItem("Français", true);
            Click += delegate
            {
                foreach (ToolStripMenuItem it in menu.Items) it.Checked = (bool)it.Tag == L.Fr;
                menu.Font = Theme.Ui(9.75f * Theme.FontZoom(this));
                menu.Show(this, new Point(0, Height + 2));
            };
            Text = L.Fr ? "Français" : "English";
        }

        void AddItem(string name, bool fr)
        {
            var it = new ToolStripMenuItem(name) { Tag = fr };
            it.Click += delegate
            {
                L.Set(fr);
                Text = L.Fr ? "Français" : "English";
                changed();
            };
            menu.Items.Add(it);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float fz = Theme.FontZoom(this);
            Font f = Theme.Icons(7.5f * fz);
            if (f == null) return;
            float s = Theme.Scale(e.Graphics, this);
            var r = new Rectangle(Width - (int)(24 * s), 0, (int)(16 * s), Height);
            TextRenderer.DrawText(e.Graphics, "\uE70D", f, r, Enabled ? Theme.SubText : Theme.DisabledText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    class LogoMark : System.Windows.Forms.Control
    {
        public string Glyph = Glyphs.Share;

        public LogoMark()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float fz = Theme.FontZoom(this);
            float s = Theme.Scale(g, this);
            g.Clear(Theme.Surface(this));
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, r, 9 * s, Theme.Accent, Color.Empty);
            Theme.Draw(g, Glyph, Theme.Icons(Height / s * 0.36f * fz), ClientRectangle, Theme.OnAccent, Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    class ZoomForm : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        public float Zoom = 1f;
        Size baseClient;
        readonly List<KeyValuePair<System.Windows.Forms.Control, Rectangle>> baseBounds = new List<KeyValuePair<System.Windows.Forms.Control, Rectangle>>();
        readonly List<KeyValuePair<System.Windows.Forms.Control, Font>> baseFonts = new List<KeyValuePair<System.Windows.Forms.Control, Font>>();
        string zoomKey;
        bool captured, applying, resizable, wasMaximized;
        const float MinZoom = 0.75f, MaxZoom = 2.5f;

        void Walk(System.Windows.Forms.Control parent)
        {
            foreach (System.Windows.Forms.Control c in parent.Controls)
            {
                baseBounds.Add(new KeyValuePair<System.Windows.Forms.Control, Rectangle>(c, c.Bounds));
                baseFonts.Add(new KeyValuePair<System.Windows.Forms.Control, Font>(c, c.Font));
                Walk(c);
            }
        }

        protected void CaptureLayout(string key, float initialZoom)
        {
            baseClient = ClientSize;
            Walk(this);
            captured = true;
            zoomKey = key;
            resizable = key != null;
            if (resizable)
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                MaximizeBox = true;
            }
            float z = key != null ? LoadZoom(key) : initialZoom;
            if (Math.Abs(z - 1f) > 0.001f) ApplyZoom(z, true);
            if (resizable && LoadMaximized(key)) WindowState = FormWindowState.Maximized;
        }

        Rectangle WorkArea()
        {
            try { return Screen.FromControl(this).WorkingArea; }
            catch { return Screen.PrimaryScreen.WorkingArea; }
        }

        float MaxFit()
        {
            var work = WorkArea();
            int ncW = Width - ClientSize.Width, ncH = Height - ClientSize.Height;
            float zw = (work.Width - ncW) / (float)baseClient.Width;
            float zh = (work.Height - ncH) / (float)baseClient.Height;
            return Math.Max(MinZoom, Math.Min(MaxZoom, Math.Min(zw, zh)));
        }

        public void ApplyZoom(float z, bool resizeWindow)
        {
            if (!captured) return;
            z = Math.Max(MinZoom, Math.Min(MaxFit(), z));
            Arrange(z, 0, 0, resizeWindow);
        }

        void Arrange(float z, int ox, int oy, bool resizeWindow)
        {
            applying = true;
            try
            {
                Zoom = z;
                float fz = Theme.SnapZoom(z);
                SuspendLayout();
                if (resizeWindow) ClientSize = new Size((int)Math.Round(baseClient.Width * z), (int)Math.Round(baseClient.Height * z));
                foreach (var kv in baseBounds)
                {
                    var b = kv.Value;
                    int dx = kv.Key.Parent == this ? ox : 0;
                    int dy = kv.Key.Parent == this ? oy : 0;
                    kv.Key.Bounds = new Rectangle((int)Math.Round(b.X * z) + dx, (int)Math.Round(b.Y * z) + dy, (int)Math.Round(b.Width * z), (int)Math.Round(b.Height * z));
                }
                foreach (var kv in baseFonts) kv.Key.Font = Theme.Scaled(kv.Value, fz);
                ResumeLayout(true);
                OnZoomed();
                Invalidate(true);
            }
            finally
            {
                applying = false;
            }
        }

        void FitMaximized()
        {
            var cs = ClientSize;
            if (cs.Width <= 0 || cs.Height <= 0) return;
            float z = Math.Min(cs.Width / (float)baseClient.Width, cs.Height / (float)baseClient.Height);
            z = Math.Max(MinZoom, Math.Min(MaxZoom, z));
            int ox = (int)Math.Round((cs.Width - baseClient.Width * z) / 2);
            int oy = (int)Math.Round((cs.Height - baseClient.Height * z) / 2);
            Arrange(z, Math.Max(0, ox), Math.Max(0, oy), false);
        }

        protected virtual void OnZoomed()
        {
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (!captured || applying || !resizable || baseClient.Width == 0) return;
            if (WindowState == FormWindowState.Maximized)
            {
                FitMaximized();
                wasMaximized = true;
                return;
            }
            if (WindowState != FormWindowState.Normal) return;
            float z = ClientSize.Width / (float)baseClient.Width;
            if (wasMaximized || Math.Abs(z - Zoom) > 0.001f) Arrange(Math.Max(MinZoom, z), 0, 0, false);
            wasMaximized = false;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (resizable && zoomKey != null) SaveMaximized(zoomKey, WindowState == FormWindowState.Maximized);
            base.OnFormClosing(e);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (resizable && zoomKey != null && WindowState == FormWindowState.Normal) SaveZoom(zoomKey, Zoom);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0214 && captured && resizable && baseClient.Height > 0)
            {
                var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                int ncW = Width - ClientSize.Width, ncH = Height - ClientSize.Height;
                double ratio = baseClient.Width / (double)baseClient.Height;
                int edge = m.WParam.ToInt32();
                int w = r.Right - r.Left - ncW;
                int h = r.Bottom - r.Top - ncH;
                if (edge == 3 || edge == 6) w = (int)Math.Round(h * ratio);
                int minW = (int)Math.Round(baseClient.Width * MinZoom);
                int maxW = (int)Math.Round(baseClient.Width * MaxFit());
                w = Math.Max(minW, Math.Min(maxW, w));
                h = (int)Math.Round(w / ratio);
                if (edge == 1 || edge == 4 || edge == 7) r.Left = r.Right - (w + ncW);
                else r.Right = r.Left + w + ncW;
                if (edge == 3 || edge == 4 || edge == 5) r.Top = r.Bottom - (h + ncH);
                else r.Bottom = r.Top + h + ncH;
                Marshal.StructureToPtr(r, m.LParam, false);
                m.Result = new IntPtr(1);
                return;
            }
            base.WndProc(ref m);
        }

        static bool LoadMaximized(string key)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\PontLAN"))
                {
                    return k != null && (k.GetValue("Max_" + key) as string) == "1";
                }
            }
            catch { return false; }
        }

        static void SaveMaximized(string key, bool max)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\PontLAN"))
                {
                    k.SetValue("Max_" + key, max ? "1" : "0", RegistryValueKind.String);
                }
            }
            catch { }
        }

        static float LoadZoom(string key)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\PontLAN"))
                {
                    string v = k == null ? null : k.GetValue("Zoom_" + key) as string;
                    float z;
                    if (v != null && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out z)) return z;
                }
            }
            catch { }
            return 1f;
        }

        static void SaveZoom(string key, float z)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\PontLAN"))
                {
                    k.SetValue("Zoom_" + key, z.ToString("0.000", CultureInfo.InvariantCulture), RegistryValueKind.String);
                }
            }
            catch { }
        }
    }

    class StartForm : ZoomForm
    {
        public string Choice;
        Label subtitle, question, footer;
        Tile server, client;

        public StartForm()
        {
            Ui.Setup(this, 704, 396);
            Text = "PontLAN";
            Ui.Add(this, new LogoMark(), 28, 24, 44, 44);
            var title = Ui.Add(this, new Label { Text = "PontLAN", Font = Theme.Semibold(16f) }, 84, 20, 300, 30);
            subtitle = Ui.Add(this, new Label { Tag = "sub" }, 84, 50, 400, 20);
            Ui.AddLanguage(this, 524, ApplyTexts);
            question = Ui.Add(this, new Label { Font = Theme.Semibold(11f) }, 28, 100, 648, 24);
            server = Ui.Add(this, new Tile { Glyph = Glyphs.Share }, 28, 136, 316, 184);
            client = Ui.Add(this, new Tile { Glyph = Glyphs.MapDrive }, 360, 136, 316, 184);
            footer = Ui.Add(this, new Label { Tag = "sub", Font = Theme.Ui(8.5f) }, 28, 350, 648, 20);
            server.Click += delegate { Choice = "--server"; Close(); };
            client.Click += delegate { Choice = "--client"; Close(); };
            title.TabStop = false;
            ApplyTexts();
            Ui.Done(this);
            CaptureLayout("start", 1f);
        }

        void ApplyTexts()
        {
            subtitle.Text = L.T("subtitle");
            question.Text = L.T("app_question");
            server.Title = L.T("tile_server_title");
            server.Description = L.T("tile_server_desc");
            client.Title = L.T("tile_client_title");
            client.Description = L.T("tile_client_desc");
            footer.Text = L.T("footer");
            server.Invalidate();
            client.Invalidate();
        }
    }

    class ServerForm : ZoomForm
    {
        Label header, whatCaption, folderCaption, codeCaption, addrCaption, addrHint, wifiCaption, wifiDesc, hotspotLabel;
        FieldBox folderBox;
        FluentButton browseBtn, startBtn, hotspotBtn, stopBtn, logBtn;
        Segmented bandBox;
        Toggle readOnlyBox, compressBox;
        CodeDisplay codeLabel;
        ProgressLine codeLife;
        AddressList addrList;
        InfoBar statusBar;
        System.Windows.Forms.Timer timer;
        string state = "Idle";
        DateTime deadline, lastSeen, okTime;
        int failures, ticks;
        string statusKey, note;
        object[] statusArgs = new object[0];
        List<string[]> addresses = new List<string[]>();
        HotspotInfo hotspot;
        bool hotspotBusy, inTick, adminMode, confirmDropAdmin, confirmFirst;
        DateTime switchTime, confirmDeadline;
        string confirmKey, confirmWho;
        const int MaxAdminTries = 5;

        public ServerForm()
        {
            Ui.Setup(this, 1024, 576);
            Ui.Add(this, new LogoMark { Glyph = Glyphs.Share }, 28, 20, 36, 36);
            header = Ui.Add(this, new Label { Font = Theme.Semibold(15f) }, 76, 22, 500, 32);
            Ui.AddLanguage(this, 844, ApplyTexts);
            logBtn = Ui.Add(this, new FluentButton { Glyph = "\uE8A5" }, 700, 24, 136, 34);
            logBtn.Click += delegate { Log.Open(); };

            var what = Ui.Add(this, new CardPanel(), 28, 72, 440, 236);
            whatCaption = Ui.Add(what, new Label { Font = Theme.Semibold(11f) }, 20, 16, 400, 24);
            folderCaption = Ui.Add(what, new Label { Tag = "sub", Font = Theme.Ui(9f) }, 20, 44, 400, 18);
            folderBox = Ui.Add(what, new FieldBox(Theme.Ui(10f)), 20, 66, 286, 36);
            folderBox.Box.ReadOnly = true;
            browseBtn = Ui.Add(what, new FluentButton { Glyph = Glyphs.Folder }, 314, 66, 106, 36);
            readOnlyBox = Ui.Add(what, new Toggle(), 20, 116, 400, 52);
            compressBox = Ui.Add(what, new Toggle(), 20, 172, 400, 52);

            startBtn = Ui.Add(this, new FluentButton { Kind = ButtonKind.Primary, Glyph = Glyphs.Play }, 28, 320, 440, 44);
            statusBar = Ui.Add(this, new InfoBar(), 28, 376, 440, 124);
            stopBtn = Ui.Add(this, new FluentButton { Kind = ButtonKind.Danger, Glyph = Glyphs.Stop }, 28, 512, 440, 44);

            var conn = Ui.Add(this, new CardPanel(), 488, 72, 508, 300);
            codeCaption = Ui.Add(conn, new Label { Font = Theme.Semibold(11f) }, 20, 16, 468, 24);
            codeLabel = Ui.Add(conn, new CodeDisplay(), 20, 46, 468, 60);
            codeLife = Ui.Add(conn, new ProgressLine(), 20, 114, 468, 8);
            addrCaption = Ui.Add(conn, new Label { Font = Theme.Semibold(11f) }, 20, 132, 468, 24);
            addrHint = Ui.Add(conn, new Label { Tag = "sub", Font = Theme.Ui(9f) }, 20, 156, 468, 18);
            addrList = Ui.Add(conn, new AddressList(), 20, 180, 468, 108);

            var wifi = Ui.Add(this, new CardPanel(), 488, 384, 508, 172);
            wifiCaption = Ui.Add(wifi, new Label { Font = Theme.Semibold(11f) }, 20, 16, 468, 24);
            wifiDesc = Ui.Add(wifi, new Label { Tag = "sub", Font = Theme.Ui(9f) }, 20, 42, 468, 18);
            bandBox = Ui.Add(wifi, new Segmented { Items = new[] { "5 GHz", "6 GHz" } }, 20, 68, 200, 36);
            hotspotBtn = Ui.Add(wifi, new FluentButton { Glyph = Glyphs.Wifi }, 230, 68, 258, 36);
            hotspotLabel = Ui.Add(wifi, new Label { Font = Theme.Ui(9.5f) }, 20, 112, 468, 50);
            bandBox.SelectedIndex = Hotspot.LoadSixGhz() ? 1 : 0;
            bandBox.SelectedIndexChanged += delegate { Hotspot.SaveSixGhz(bandBox.SelectedIndex == 1); };
            Ui.Done(this);
            CaptureLayout("server", 1f);

            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += delegate { try { Tick(); } catch { } };
            browseBtn.Click += delegate { Browse(); };
            startBtn.Click += delegate { StartSharing(); };
            hotspotBtn.Click += delegate { ToggleHotspot(); };
            stopBtn.Click += delegate { StopSharing("st_ended"); };
            FormClosing += delegate
            {
                timer.Stop();
                if (state != "Idle") Core.Cleanup();
                StopHotspotIfOurs();
            };
            ResetUi();
            SetStatus("st_idle");
            ApplyTexts();
        }

        void ApplyTexts()
        {
            Text = L.T("srv_title");
            logBtn.Text = L.T("log_btn");
            header.Text = L.T("tile_server_title");
            whatCaption.Text = L.T("srv_card_what");
            folderCaption.Text = L.T("srv_folder");
            browseBtn.Text = L.T("srv_browse");
            readOnlyBox.Text = L.T("srv_readonly_t");
            readOnlyBox.Description = L.T("srv_readonly_d");
            compressBox.Text = L.T("srv_compress_t");
            compressBox.Description = L.T("srv_compress_d");
            startBtn.Text = L.T("srv_start");
            hotspotBtn.Text = hotspotBusy ? L.T("srv_hotspot_busy") : L.T(hotspot != null ? "srv_hotspot_off" : "srv_hotspot_on");
            codeCaption.Text = L.T("srv_code");
            addrCaption.Text = L.T("srv_addr");
            addrHint.Text = L.T("srv_addr_hint");
            wifiCaption.Text = L.T("srv_card_wifi");
            wifiDesc.Text = L.T("srv_wifi_desc");
            stopBtn.Text = L.T("srv_end");
            addrList.EmptyText = L.T("srv_no_code_yet");
            readOnlyBox.Invalidate();
            compressBox.Invalidate();
            RenderAddresses();
            RenderHotspot();
            RenderStatus();
        }

        static InfoKind KindFor(string key)
        {
            switch (key)
            {
                case "st_connected": return InfoKind.Success;
                case "st_connected_admin":
                case "st_too_many": return InfoKind.Error;
                case "st_waiting":
                case "st_preparing":
                case "st_acl":
                case "st_share":
                case "st_stopping":
                case "st_unlocking":
                case "st_switching": return InfoKind.Info;
                default: return InfoKind.Neutral;
            }
        }

        void SetStatus(string key, params object[] args)
        {
            statusKey = key;
            statusArgs = args ?? new object[0];
            RenderStatus();
            Application.DoEvents();
        }

        void RenderStatus()
        {
            string text = statusKey == null ? "" : L.F(statusKey, statusArgs);
            if (note != null) text += "\n" + L.T(note);
            statusBar.Kind = KindFor(statusKey);
            statusBar.Text = text;
        }

        void RenderAddresses()
        {
            if (state == "Idle")
            {
                addrList.Items = new List<string[]>();
                return;
            }
            addrList.Items = addresses.Count > 0 ? addresses : new List<string[]> { new[] { Environment.MachineName, "kind_other" } };
        }

        void RenderHotspot()
        {
            if (hotspot == null) { hotspotLabel.Text = ""; return; }
            string text = L.F("srv_hotspot_info", hotspot.Ssid, hotspot.Passphrase, hotspot.Band);
            if (hotspot.Fallback) text += "\n" + L.T("hs_fallback");
            else if (hotspot.SixGhz) text += "\n" + L.T("hs_6ghz_hint");
            hotspotLabel.Text = text;
        }

        void RefreshAddresses()
        {
            addresses = Core.GetLanAddresses();
            RenderAddresses();
        }

        void ResetUi()
        {
            startBtn.Enabled = browseBtn.Enabled = readOnlyBox.Enabled = compressBox.Enabled = true;
            stopBtn.Enabled = false;
            addresses = new List<string[]>();
            codeLabel.Code = "";
            codeLabel.Dim = false;
            codeLife.Value = -1;
            note = null;
            RenderAddresses();
        }

        void Browse()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = L.T("dlg_browse");
                dlg.ShowNewFolderButton = false;
                if (dlg.ShowDialog(this) == DialogResult.OK) folderBox.Box.Text = dlg.SelectedPath;
            }
        }

        void ToggleHotspot()
        {
            if (hotspotBusy) return;
            hotspotBusy = true;
            hotspotBtn.Enabled = bandBox.Enabled = false;
            ApplyTexts();
            Cursor = Cursors.WaitCursor;
            try
            {
                if (hotspot == null)
                {
                    var info = Hotspot.Start(bandBox.SelectedIndex == 1);
                    if (info.Error != null)
                    {
                        Ui.Info(this, info.Error, MessageBoxIcon.Warning);
                    }
                    else
                    {
                        hotspot = info;
                        for (int i = 0; i < 20 && state != "Idle"; i++)
                        {
                            RefreshAddresses();
                            if (addresses.Any(a => a[1] == "kind_hotspot")) break;
                            Application.DoEvents();
                            Thread.Sleep(500);
                        }
                    }
                }
                else
                {
                    Hotspot.Stop(hotspot);
                    hotspot = null;
                    if (state != "Idle") RefreshAddresses();
                }
            }
            finally
            {
                hotspotBusy = false;
                hotspotBtn.Enabled = true;
                bandBox.Enabled = hotspot == null;
                Cursor = Cursors.Default;
                ApplyTexts();
            }
        }

        void StopHotspotIfOurs()
        {
            if (hotspot != null && hotspot.StartedByUs)
            {
                try { Hotspot.Stop(hotspot); } catch { }
            }
            hotspot = null;
        }

        void StartSharing()
        {
            string folder = folderBox.Box.Text;
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                Ui.Info(this, L.T("msg_pick_folder"), MessageBoxIcon.Information);
                return;
            }
            bool readOnly = readOnlyBox.Checked;
            bool compress = compressBox.Checked;
            startBtn.Enabled = browseBtn.Enabled = readOnlyBox.Enabled = compressBox.Enabled = false;
            Cursor = Cursors.WaitCursor;
            try
            {
                SetStatus("st_preparing");
                Core.Cleanup();
                Core.EnsureServerService();
                string code = Core.NewCode();
                Core.SetState("Path", folder);
                Core.CreateUser(code);
                var sid = Core.GetUserSid();
                Core.SetState("Sid", sid.Value);
                if (!Core.IsDriveRoot(folder))
                {
                    SetStatus("st_acl");
                    Core.SetState("Ace", "1");
                    Core.AddAce(folder, sid, readOnly);
                }
                SetStatus("st_share");
                Core.CreateCtlDir(sid);
                bool compressed = Core.AddShare(Core.ShareName, folder, sid, readOnly ? Core.ReadMask : Core.ChangeMask, compress);
                Core.AddShare(Core.CtlShareName, Core.CtlDir, sid, Core.ChangeMask, false);
                Core.OpenFirewall();
                Log.Write("Sharing started (" + (Core.IsDriveRoot(folder) ? "drive root" : "folder") + ", read-only=" + readOnly + ", compression=" + compressed + ")");
                note = compress && !compressed ? "st_nocompress" : null;
                state = "Waiting";
                RefreshAddresses();
                codeLabel.Code = code;
                codeLabel.Dim = false;
                deadline = DateTime.Now.AddMinutes(Core.CodeRotateMinutes);
                failures = 0;
                adminMode = false;
                stopBtn.Enabled = true;
                timer.Start();
                Tick();
            }
            catch (Exception ex)
            {
                Log.Write("Start sharing failed: " + ex.Message);
                state = "Idle";
                Core.Cleanup();
                ResetUi();
                SetStatus("st_idle");
                Ui.Info(this, L.F("msg_start_failed", ex.Message), MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        void StopSharing(string messageKey)
        {
            Log.Write("Sharing stopped: " + messageKey);
            timer.Stop();
            state = "Idle";
            SetStatus("st_stopping");
            Core.Cleanup();
            StopHotspotIfOurs();
            ResetUi();
            ApplyTexts();
            SetStatus(messageKey);
        }

        void BurnCode()
        {
            try { Core.SetPassword(Core.NewSecret()); } catch { }
            codeLabel.Dim = true;
            codeLife.Value = -1;
        }

        void WriteResult(string status, string value, string extra)
        {
            string tmp = Path.Combine(Core.CtlDir, "result.tmp");
            string res = Path.Combine(Core.CtlDir, "result.txt");
            File.WriteAllText(tmp, status + "\n" + value + "\n" + extra, Core.Utf8);
            if (File.Exists(res)) File.Delete(res);
            File.Move(tmp, res);
        }

        void HandleControlRequest()
        {
            string req = Path.Combine(Core.CtlDir, "request.txt");
            if (!File.Exists(req)) return;
            string[] lines;
            try { lines = File.ReadAllText(req, Core.Utf8).Split('\n'); }
            catch { return; }
            Core.WipeAndDelete(req);
            string cmd = lines.Length > 0 ? lines[0].Trim('\r') : "";
            if (cmd == "HOTSPOT")
            {
                HandleHotspotRequest(lines.Length > 1 ? lines[1].Trim('\r') : "5");
                return;
            }
            if (cmd == "READY")
            {
                Log.Write("Receiver confirmed the connection");
                WriteResult("OK", "", "");
                if (state == "Confirming") Confirm();
                return;
            }
            if (cmd != "ADMIN") return;
            if (failures >= MaxAdminTries)
            {
                WriteResult("FAIL", "fail_locked", "0");
                return;
            }
            string account = lines.Length > 1 ? lines[1].Trim('\r') : "";
            string password = lines.Length > 2 ? lines[2].Trim('\r') : "";
            string reason;
            if (!Core.ValidateAdmin(account, password, out reason))
            {
                failures++;
                int left = MaxAdminTries - failures;
                Log.Write("Administrator access refused (" + reason + "), " + left + " attempt(s) left");
                WriteResult("FAIL", reason, left.ToString());
                return;
            }
            Log.Write("Administrator access granted, waiting for the receiver to reconnect");
            SetStatus("st_unlocking");
            Core.EnableRemoteAdmin();
            string next = Core.NewSecret();
            Core.SetPassword(next);
            WriteResult("OK", next, "");
            okTime = DateTime.Now;
            state = "Elevating";
        }

        void HandleHotspotRequest(string band)
        {
            bool six = band == "6";
            Log.Write("Receiver asks for a direct Wi-Fi at " + (six ? "6" : "5") + " GHz");
            SetStatus("st_switching", six ? "6 GHz" : "5 GHz");
            hotspotBusy = true;
            hotspotBtn.Enabled = bandBox.Enabled = false;
            ApplyTexts();
            try
            {
                if (hotspot != null)
                {
                    try { Hotspot.Stop(hotspot); } catch { }
                    hotspot = null;
                }
                var info = Hotspot.Start(six);
                if (info.Error != null)
                {
                    Log.Write("Direct Wi-Fi failed: " + info.Error);
                    WriteResult("FAIL", info.Error, "");
                    return;
                }
                hotspot = info;
                Log.Write("Direct Wi-Fi on: band " + info.Band + ", auth " + info.Auth + ", fallback=" + info.Fallback);
                if (adminMode) Core.EnableRemoteAdmin();
                string next = Core.NewSecret();
                Core.SetPassword(next);
                WriteResult("OK", next, string.Join("\n", new[] { info.Ssid, info.Passphrase, info.SixGhz ? "6" : "5", info.Auth ?? "0", info.Fallback ? "1" : "0" }));
                switchTime = DateTime.Now;
                state = "Switching";
                RefreshAddresses();
            }
            finally
            {
                hotspotBusy = false;
                hotspotBtn.Enabled = true;
                ApplyTexts();
            }
        }

        void BeginConfirm(string key, string who, bool dropAdmin, bool first)
        {
            state = "Confirming";
            confirmKey = key;
            confirmWho = who;
            confirmDropAdmin = dropAdmin;
            confirmFirst = first;
            confirmDeadline = DateTime.Now.AddSeconds(15);
            lastSeen = DateTime.Now;
            Log.Write("Session from " + who + ", waiting for the receiver to confirm");
            SetStatus(first ? "st_connecting" : "st_unlocking", who);
        }

        void Confirm()
        {
            state = "Connected";
            lastSeen = DateTime.Now;
            BurnCode();
            if (confirmDropAdmin) { try { Core.DropRemoteAdmin(); } catch { } }
            Log.Write("Connection confirmed (" + confirmKey + ") from " + confirmWho);
            SetStatus(confirmKey, confirmWho);
        }

        void Tick()
        {
            if (inTick) return;
            inTick = true;
            try { TickCore(); }
            finally { inTick = false; }
        }

        void TickCore()
        {
            if (++ticks % 5 == 0 && state != "Idle") RefreshAddresses();
            var sessions = Core.GetSessions();
            switch (state)
            {
                case "Waiting":
                    if (sessions.Count > 0)
                    {
                        BeginConfirm("st_connected", sessions[0].Client, false, true);
                    }
                    else
                    {
                        if (DateTime.Now >= deadline)
                        {
                            string fresh = Core.NewCode();
                            Core.SetPassword(fresh);
                            codeLabel.Code = fresh;
                            deadline = DateTime.Now.AddMinutes(Core.CodeRotateMinutes);
                        }
                        var left = deadline - DateTime.Now;
                        codeLife.Value = (float)(left.TotalSeconds / (Core.CodeRotateMinutes * 60.0));
                        SetStatus("st_waiting", (int)left.TotalMinutes, left.Seconds);
                    }
                    break;
                case "Connected":
                    if (sessions.Count > 0)
                    {
                        lastSeen = DateTime.Now;
                        HandleControlRequest();
                    }
                    else if ((DateTime.Now - lastSeen).TotalSeconds > 20)
                    {
                        StopSharing("st_receiver_left");
                    }
                    break;
                case "Elevating":
                    double since = (DateTime.Now - okTime).TotalSeconds;
                    bool isNew = sessions.Any(s => s.Seconds <= since + 2);
                    if (isNew || (since > 60 && sessions.Count > 0))
                    {
                        adminMode = true;
                        BeginConfirm("st_connected_admin", sessions[0].Client, true, false);
                    }
                    else if (since > 60)
                    {
                        StopSharing("st_no_return");
                    }
                    break;
                case "Confirming":
                    if (sessions.Count > 0) lastSeen = DateTime.Now;
                    HandleControlRequest();
                    if (state != "Confirming") break;
                    if (sessions.Count > 0 && DateTime.Now >= confirmDeadline)
                    {
                        Log.Write("No confirmation from the receiver, assuming an older version: connection accepted");
                        Confirm();
                    }
                    else if (sessions.Count == 0 && (DateTime.Now - lastSeen).TotalSeconds > 6)
                    {
                        if (confirmFirst)
                        {
                            Log.Write("Receiver left before confirming: the code stays valid");
                            state = "Waiting";
                            codeLabel.Dim = false;
                        }
                        else if ((DateTime.Now - lastSeen).TotalSeconds > 20)
                        {
                            StopSharing("st_receiver_left");
                        }
                    }
                    break;
                case "Switching":
                    HandleControlRequest();
                    if (state != "Switching") break;
                    double sw = (DateTime.Now - switchTime).TotalSeconds;
                    var newer = sessions.Where(x => x.Seconds <= sw + 2).ToList();
                    if (newer.Count > 0 || (sw > 120 && sessions.Count > 0))
                    {
                        string who = (newer.Count > 0 ? newer[0] : sessions[0]).Client;
                        BeginConfirm(adminMode ? "st_connected_admin" : "st_connected", who, adminMode, false);
                    }
                    else if (sw > 120)
                    {
                        StopSharing("st_receiver_left");
                    }
                    break;
            }
        }
    }

    class AdminDialog : ZoomForm
    {
        public TextBox AccountBox, PasswordBox;

        public AdminDialog(float zoom)
        {
            Ui.Setup(this, 460, 352);
            Text = L.T("adm_title");
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            var mark = Ui.Add(this, new LogoMark { Glyph = Glyphs.Shield }, 24, 20, 36, 36);
            Ui.Add(this, new Label { Text = L.T("adm_header"), Font = Theme.Semibold(14f) }, 72, 24, 360, 30);
            var warn = Ui.Add(this, new InfoBar { Kind = InfoKind.Warning }, 24, 70, 412, 76);
            warn.Text = L.T("adm_warn_title") + "\n" + L.T("adm_warn");
            Ui.Add(this, new Label { Text = L.T("adm_account"), Tag = "sub", Font = Theme.Ui(9f) }, 24, 158, 412, 18);
            var account = Ui.Add(this, new FieldBox(Theme.Ui(10.5f)), 24, 178, 412, 36);
            AccountBox = account.Box;
            Ui.Add(this, new Label { Text = L.T("adm_password"), Tag = "sub", Font = Theme.Ui(9f) }, 24, 224, 412, 18);
            var password = Ui.Add(this, new FieldBox(Theme.Ui(10.5f)), 24, 244, 412, 36);
            PasswordBox = password.Box;
            PasswordBox.UseSystemPasswordChar = true;
            var cancel = Ui.Add(this, new FluentButton { Text = L.T("adm_cancel") }, 212, 300, 108, 36);
            var ok = Ui.Add(this, new FluentButton { Text = L.T("adm_ok"), Kind = ButtonKind.Primary, Glyph = Glyphs.Key }, 328, 300, 108, 36);
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok;
            CancelButton = cancel;
            mark.TabStop = false;
            Ui.Done(this);
            CaptureLayout(null, zoom);
            Shown += delegate { AccountBox.Focus(); };
        }
    }

    static class Wlan
    {
        const string ProfileName = "PontLAN-Direct";

        [DllImport("wlanapi.dll")]
        static extern int WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr handle);

        [DllImport("wlanapi.dll")]
        static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        static extern int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);

        [DllImport("wlanapi.dll")]
        static extern int WlanScan(IntPtr handle, ref Guid iface, IntPtr ssid, IntPtr ie, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        static extern int WlanGetAvailableNetworkList(IntPtr handle, ref Guid iface, uint flags, IntPtr reserved, out IntPtr list);

        [DllImport("wlanapi.dll")]
        static extern int WlanQueryInterface(IntPtr handle, ref Guid iface, int opcode, IntPtr reserved, out int size, out IntPtr data, IntPtr valueType);

        [DllImport("wlanapi.dll")]
        static extern void WlanFreeMemory(IntPtr memory);

        static bool Open(out IntPtr handle, out Guid iface)
        {
            handle = IntPtr.Zero;
            iface = Guid.Empty;
            uint ver;
            try
            {
                if (WlanOpenHandle(2, IntPtr.Zero, out ver, out handle) != 0) return false;
            }
            catch
            {
                return false;
            }
            IntPtr list;
            if (WlanEnumInterfaces(handle, IntPtr.Zero, out list) != 0)
            {
                WlanCloseHandle(handle, IntPtr.Zero);
                return false;
            }
            try
            {
                if (Marshal.ReadInt32(list) < 1)
                {
                    WlanCloseHandle(handle, IntPtr.Zero);
                    return false;
                }
                var g = new byte[16];
                Marshal.Copy(new IntPtr(list.ToInt64() + 8), g, 0, 16);
                iface = new Guid(g);
                return true;
            }
            finally
            {
                WlanFreeMemory(list);
            }
        }

        public static bool HasWifi()
        {
            IntPtr h;
            Guid g;
            if (!Open(out h, out g)) return false;
            WlanCloseHandle(h, IntPtr.Zero);
            return true;
        }

        public static string CurrentProfile()
        {
            IntPtr h;
            Guid g;
            if (!Open(out h, out g)) return null;
            try
            {
                int size;
                IntPtr data;
                if (WlanQueryInterface(h, ref g, 7, IntPtr.Zero, out size, out data, IntPtr.Zero) != 0) return null;
                try
                {
                    string name = Marshal.PtrToStringUni(new IntPtr(data.ToInt64() + 8));
                    return string.IsNullOrEmpty(name) || name == ProfileName ? null : name;
                }
                finally
                {
                    WlanFreeMemory(data);
                }
            }
            finally
            {
                WlanCloseHandle(h, IntPtr.Zero);
            }
        }

        public static int WaitForSsid(string ssid, int seconds)
        {
            IntPtr h;
            Guid g;
            if (!Open(out h, out g)) return 2;
            try
            {
                var until = DateTime.Now.AddSeconds(seconds);
                while (DateTime.Now < until)
                {
                    int rc = WlanScan(h, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    if (rc == 5) return 5;
                    Ui.Pump(3500);
                    IntPtr list;
                    rc = WlanGetAvailableNetworkList(h, ref g, 0, IntPtr.Zero, out list);
                    if (rc == 5) { Log.Write("Wi-Fi scan refused by Windows (location access)"); return 5; }
                    if (rc != 0) { Log.Write("Wi-Fi scan error " + rc); continue; }
                    try
                    {
                        int count = Marshal.ReadInt32(list);
                        Log.Write("Wi-Fi scan: " + count + " network(s) visible");
                        for (int i = 0; i < count; i++)
                        {
                            long item = list.ToInt64() + 8 + (long)i * 628;
                            int len = Marshal.ReadInt32(new IntPtr(item + 512));
                            if (len <= 0 || len > 32) continue;
                            var b = new byte[len];
                            Marshal.Copy(new IntPtr(item + 516), b, 0, len);
                            if (Encoding.UTF8.GetString(b) == ssid) return 0;
                        }
                    }
                    finally
                    {
                        WlanFreeMemory(list);
                    }
                }
                Log.Write("Wi-Fi scan: the direct Wi-Fi was not found");
                return 1;
            }
            finally
            {
                WlanCloseHandle(h, IntPtr.Zero);
            }
        }

        static int Netsh(string args)
        {
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), args)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit(20000);
                    int code = p.HasExited ? p.ExitCode : -1;
                    string shown = args.Contains("filename=") ? "wlan add profile (file)" : args;
                    Log.Write("netsh " + shown + " -> " + code + " | " + string.Join(" / ", output.Split('\n').Select(x => x.Trim('\r', ' ')).Where(x => x.Length > 0).ToArray()));
                    return code;
                }
            }
            catch (Exception ex)
            {
                Log.Write("netsh failed: " + ex.Message);
                return -1;
            }
        }

        public static bool Join(string ssid, string passphrase, bool wpa3)
        {
            DeleteProfile();
            string hex = BitConverter.ToString(Encoding.UTF8.GetBytes(ssid)).Replace("-", "");
            string xml = "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>" + ProfileName + "</name>"
                + "<SSIDConfig><SSID><hex>" + hex + "</hex></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>manual</connectionMode>"
                + "<MSM><security><authEncryption><authentication>" + (wpa3 ? "WPA3SAE" : "WPA2PSK") + "</authentication><encryption>AES</encryption><useOneX>false</useOneX></authEncryption>"
                + "<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>" + SecurityElement.Escape(passphrase ?? "") + "</keyMaterial></sharedKey></security></MSM></WLANProfile>";
            string file = Path.Combine(Path.GetTempPath(), "PontLAN-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(file, xml, new UTF8Encoding(false));
                if (Netsh("wlan add profile filename=\"" + file + "\" user=current") != 0) return false;
            }
            finally
            {
                try { File.Delete(file); } catch { }
            }
            if (Netsh("wlan connect name=\"" + ProfileName + "\"") == 0) return true;
            Ui.Pump(3000);
            return Netsh("wlan connect name=\"" + ProfileName + "\"") == 0;
        }

        public static void DeleteProfile()
        {
            Netsh("wlan delete profile name=\"" + ProfileName + "\"");
        }

        public static void ConnectProfile(string name)
        {
            if (!string.IsNullOrEmpty(name)) Netsh("wlan connect name=\"" + name + "\"");
        }

        public static bool WaitForIp(bool hotspot, int seconds)
        {
            var until = DateTime.Now.AddSeconds(seconds);
            while (DateTime.Now < until)
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 || ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        bool onHotspot = ip.StartsWith("192.168.137.") && ip != "192.168.137.1";
                        if (hotspot && onHotspot) return true;
                        if (!hotspot && !ip.StartsWith("192.168.137.") && !ip.StartsWith("169.254.")) return true;
                    }
                }
                Ui.Pump(1000);
            }
            return false;
        }
    }

    class ClientForm : ZoomForm
    {
        const string VerbKey = @"Software\Classes\Directory\shell\PontLANAdmin";
        const int CopyDataId = 0x504C;
        static readonly string[] Titles = { "PontLAN - Receiver", "PontLAN - Receveur" };

        Label header, serverCaption, addrCaption, codeCaption, driveCaption, driveLetter, driveSub;
        FieldBox addrBox, codeBox;
        Toggle asAdminBox;
        FluentButton connectBtn, openBtn, adminBtn, disconnectBtn, directBtn, logBtn;
        InfoBar statusBar, hintBar;
        Chip chipLink, chipAdmin;
        NotifyIcon tray;
        ToolStripMenuItem trayOpen, trayAdmin, trayEnd;
        System.Windows.Forms.Timer keepAlive;
        string letter, server, labelKey, statusKey, lastCtlError, previousProfile, directBand;
        object[] statusArgs = new object[0];
        bool isAdmin, direct, busy;

        public ClientForm()
        {
            Ui.Setup(this, 1024, 576);
            Ui.Add(this, new LogoMark { Glyph = Glyphs.MapDrive }, 28, 20, 36, 36);
            header = Ui.Add(this, new Label { Font = Theme.Semibold(15f) }, 76, 22, 500, 32);
            Ui.AddLanguage(this, 844, ApplyTexts);
            logBtn = Ui.Add(this, new FluentButton { Glyph = "\uE8A5" }, 700, 24, 136, 34);
            logBtn.Click += delegate { Log.Open(); };

            var left = Ui.Add(this, new CardPanel(), 28, 72, 440, 256);
            serverCaption = Ui.Add(left, new Label { Font = Theme.Semibold(11f) }, 20, 16, 400, 24);
            addrCaption = Ui.Add(left, new Label { Tag = "sub", Font = Theme.Ui(9f) }, 20, 44, 400, 18);
            addrBox = Ui.Add(left, new FieldBox(Theme.Mono(12f, false)), 20, 64, 400, 38);
            codeCaption = Ui.Add(left, new Label { Tag = "sub", Font = Theme.Ui(9f) }, 20, 110, 400, 18);
            codeBox = Ui.Add(left, new FieldBox(Theme.Mono(17f, true)), 20, 130, 400, 46);
            codeBox.Box.CharacterCasing = CharacterCasing.Upper;
            codeBox.Box.MaxLength = 14;
            asAdminBox = Ui.Add(left, new Toggle(), 20, 190, 400, 52);
            connectBtn = Ui.Add(this, new FluentButton { Kind = ButtonKind.Primary, Glyph = Glyphs.Link }, 28, 340, 440, 44);
            statusBar = Ui.Add(this, new InfoBar(), 28, 396, 440, 160);

            var right = Ui.Add(this, new CardPanel(), 488, 72, 508, 296);
            driveCaption = Ui.Add(right, new Label { Font = Theme.Semibold(11f) }, 20, 16, 468, 24);
            Ui.Add(right, new LogoMark { Glyph = Glyphs.MapDrive }, 20, 50, 52, 52);
            driveLetter = Ui.Add(right, new Label { Font = Theme.Semibold(20f) }, 84, 46, 404, 36);
            driveSub = Ui.Add(right, new Label { Tag = "sub", Font = Theme.Ui(9f), AutoEllipsis = true }, 84, 82, 404, 20);
            chipLink = Ui.Add(right, new Chip(), 20, 112, 100, 24);
            chipAdmin = Ui.Add(right, new Chip { Kind = InfoKind.Error }, 126, 112, 100, 24);
            openBtn = Ui.Add(right, new FluentButton { Glyph = Glyphs.FolderOpen }, 20, 148, 468, 40);
            adminBtn = Ui.Add(right, new FluentButton { Glyph = Glyphs.Shield }, 20, 196, 468, 40);
            directBtn = Ui.Add(right, new FluentButton { Glyph = Glyphs.Wifi }, 20, 244, 468, 40);
            hintBar = Ui.Add(this, new InfoBar { Kind = InfoKind.Warning }, 488, 380, 508, 120);
            disconnectBtn = Ui.Add(this, new FluentButton { Kind = ButtonKind.Danger, Glyph = Glyphs.Stop }, 488, 512, 508, 44);
            AcceptButton = connectBtn;
            Ui.Done(this);
            CaptureLayout("client", 1f);

            tray = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, Visible = false, Text = "PontLAN" };
            var menu = new ContextMenuStrip();
            trayOpen = new ToolStripMenuItem("", null, delegate { OpenPath(null); });
            trayAdmin = new ToolStripMenuItem("", null, delegate { if (letter != null && !isAdmin && !busy) RequestAdmin(null, null, null); });
            trayEnd = new ToolStripMenuItem("", null, delegate { EndTransfer(); });
            menu.Items.AddRange(new ToolStripItem[] { trayOpen, trayAdmin, trayEnd });
            menu.Renderer = new ThemedMenuRenderer();
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { BringUp(); };

            keepAlive = new System.Windows.Forms.Timer { Interval = 30000 };
            keepAlive.Tick += delegate { KeepAlive(); };
            connectBtn.Click += delegate { Connect(); };
            openBtn.Click += delegate { OpenPath(null); };
            adminBtn.Click += delegate { RequestAdmin(null, null, null); };
            disconnectBtn.Click += delegate { EndTransfer(); };
            directBtn.Click += delegate { SwitchToDirect(); };
            FormClosing += delegate { Disconnect(); };
            FormClosed += delegate { tray.Dispose(); };
            RemoveContextMenu();
            try { Wlan.DeleteProfile(); } catch { }
            ResetUi();
            SetStatus("cst_idle");
            ApplyTexts();
        }

        void ApplyTexts()
        {
            Text = L.T("cli_title");
            logBtn.Text = L.T("log_btn");
            header.Text = L.T("tile_client_title");
            serverCaption.Text = L.T("cli_card_server");
            addrCaption.Text = L.T("cli_addr");
            codeCaption.Text = L.T("srv_code");
            asAdminBox.Text = L.T("cli_asadmin");
            asAdminBox.Description = L.T("cli_asadmin_d");
            connectBtn.Text = L.T("cli_connect");
            driveCaption.Text = L.T("cli_card_drive");
            hintBar.Text = L.T("cli_hint");
            openBtn.Text = trayOpen.Text = L.T("cli_open");
            adminBtn.Text = trayAdmin.Text = L.T("cli_admin");
            disconnectBtn.Text = trayEnd.Text = L.T("srv_end");
            directBtn.Text = L.T("cli_direct");
            asAdminBox.Invalidate();
            UpdateDrive();
            RenderStatus();
            if (letter != null) RegisterContextMenu(letter);
        }

        static InfoKind KindFor(string key)
        {
            switch (key)
            {
                case "cst_connected":
                case "cst_dw_done": return InfoKind.Success;
                case "cst_connected_admin": return InfoKind.Error;
                case "cst_connecting":
                case "cst_asking":
                case "cst_reconnecting":
                case "cst_dw_asking":
                case "cst_dw_looking":
                case "cst_dw_joining":
                case "cst_dw_back": return InfoKind.Info;
                case "cst_idle":
                case "cst_ended": return InfoKind.Neutral;
                default: return InfoKind.Warning;
            }
        }

        void SetStatus(string key, params object[] args)
        {
            statusKey = key;
            statusArgs = args ?? new object[0];
            RenderStatus();
            Application.DoEvents();
        }

        void SetRawStatus(string text)
        {
            statusKey = null;
            statusArgs = new object[] { text };
            RenderStatus();
        }

        void RenderStatus()
        {
            statusBar.Kind = statusKey == null ? InfoKind.Warning : KindFor(statusKey);
            statusBar.Text = statusKey == null ? (statusArgs.Length > 0 ? statusArgs[0].ToString() : "") : L.F(statusKey, statusArgs);
        }

        protected override void OnZoomed()
        {
            if (driveLetter != null) UpdateDrive();
        }

        void UpdateDrive()
        {
            bool on = letter != null;
            driveLetter.Text = on ? letter + ":" : L.T("cli_no_drive");
            driveLetter.Font = Theme.Scaled(on ? Theme.Semibold(20f) : Theme.Semibold(13f), Theme.FontZoom(this));
            driveSub.Text = on ? "PontLAN (" + server + ")" : L.T("cli_no_drive_d");
            chipLink.Visible = on;
            chipAdmin.Visible = on && isAdmin;
            if (!on) return;
            chipLink.Kind = direct ? InfoKind.Info : InfoKind.Neutral;
            chipLink.Text = direct ? L.F("badge_direct", directBand + " GHz") : L.T("badge_router");
            chipAdmin.Text = L.T("badge_admin");
            int gap = (int)(6 * Theme.Scale(this));
            chipLink.Width = chipLink.Measure();
            chipAdmin.Left = chipLink.Right + gap;
            chipAdmin.Width = chipAdmin.Measure();
            chipLink.Invalidate();
            chipAdmin.Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x004A)
            {
                var cds = (Native.COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(Native.COPYDATASTRUCT));
                if (cds.dwData == new IntPtr(CopyDataId) && cds.cbData > 0)
                {
                    string path = Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2).TrimEnd('\0');
                    BeginInvoke((MethodInvoker)delegate { HandleOpenAdmin(path); });
                    m.Result = new IntPtr(1);
                    return;
                }
            }
            base.WndProc(ref m);
        }

        public static void SendOpenAdmin(string path)
        {
            IntPtr hwnd = IntPtr.Zero;
            foreach (var t in Titles)
            {
                hwnd = Native.FindWindow(null, t);
                if (hwnd != IntPtr.Zero) break;
            }
            if (hwnd == IntPtr.Zero)
            {
                RemoveContextMenu();
                MessageBox.Show(L.T("msg_not_connected"), "PontLAN", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            Native.AllowSetForegroundWindow(pid);
            byte[] bytes = Encoding.Unicode.GetBytes(path + "\0");
            IntPtr mem = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, mem, bytes.Length);
                var cds = new Native.COPYDATASTRUCT { dwData = new IntPtr(CopyDataId), cbData = bytes.Length, lpData = mem };
                Native.SendMessage(hwnd, 0x004A, IntPtr.Zero, ref cds);
            }
            finally
            {
                Marshal.FreeHGlobal(mem);
            }
        }

        static void RegisterContextMenu(string driveLetter)
        {
            try
            {
                string exe = Application.ExecutablePath;
                using (var k = Registry.CurrentUser.CreateSubKey(VerbKey))
                {
                    k.SetValue("", L.T("cli_verb"));
                    k.SetValue("Icon", "\"" + exe + "\",0");
                    k.SetValue("AppliesTo", "System.ItemPathDisplay:~<\"" + driveLetter + ":\"");
                    using (var c = k.CreateSubKey("command"))
                    {
                        c.SetValue("", "\"" + exe + "\" --open-admin \"%V\" --lang " + L.Code);
                    }
                }
                Native.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        public static void RemoveContextMenu()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(VerbKey, false); } catch { }
        }

        void BringUp()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show();
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        void HandleOpenAdmin(string path)
        {
            BringUp();
            if (busy) return;
            if (letter == null || !path.StartsWith(letter + ":", StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("cst_not_on_drive");
                return;
            }
            if (isAdmin)
            {
                OpenPath(path);
                return;
            }
            RequestAdmin(path, null, null);
        }

        void ResetUi()
        {
            SetFieldsLocked(false);
            connectBtn.Enabled = asAdminBox.Enabled = true;
            openBtn.Enabled = adminBtn.Enabled = disconnectBtn.Enabled = directBtn.Enabled = false;
            hintBar.Visible = false;
            tray.Visible = false;
            UpdateDrive();
        }

        void SetFieldsLocked(bool locked)
        {
            foreach (var f in new[] { addrBox, codeBox })
            {
                f.Box.ReadOnly = locked;
                f.Box.TabStop = !locked;
                f.Box.ForeColor = locked ? Theme.SubText : Theme.Text;
            }
        }

        void SetConnectedUi()
        {
            SetFieldsLocked(true);
            connectBtn.Enabled = asAdminBox.Enabled = false;
            openBtn.Enabled = disconnectBtn.Enabled = true;
            adminBtn.Enabled = trayAdmin.Enabled = !isAdmin;
            directBtn.Enabled = !direct;
            hintBar.Visible = !isAdmin;
            string tip = "PontLAN - " + letter + ": (" + server + ")" + (isAdmin ? " ADMIN" : "");
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            tray.Visible = true;
            UpdateDrive();
        }

        void SetLabel()
        {
            labelKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\MountPoints2\##" + server + "#" + Core.ShareName;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(labelKey))
                {
                    k.SetValue("_LabelFromReg", "PontLAN (" + server + ")", RegistryValueKind.String);
                }
            }
            catch { }
        }

        void RemoveLabel()
        {
            if (labelKey == null) return;
            try { Registry.CurrentUser.DeleteSubKeyTree(labelKey, false); } catch { }
            labelKey = null;
        }

        string Unc(string share)
        {
            return @"\\" + server + @"\" + share;
        }

        int MapAll(string password)
        {
            DropAll();
            int rc = 0;
            int format = 0;
            foreach (string user in new[] { server + "\\" + Core.UserName, Core.UserName })
            {
                format++;
                rc = Native.WNetAddConnection2(new Native.NETRESOURCE { dwType = 1, lpLocalName = letter + ":", lpRemoteName = Unc(Core.ShareName) }, password, user, 0);
                Log.Write("Map drive " + letter + ": to " + server + " (user format " + format + ") -> " + rc);
                if (rc == 0)
                {
                    int rc2 = Native.WNetAddConnection2(new Native.NETRESOURCE { dwType = 1, lpRemoteName = Unc(Core.CtlShareName) }, password, user, 0);
                    if (rc2 != 0) rc2 = Native.WNetAddConnection2(new Native.NETRESOURCE { dwType = 1, lpRemoteName = Unc(Core.CtlShareName) }, null, null, 0);
                    Log.Write("Map control share -> " + rc2);
                    if (rc2 != 0)
                    {
                        DropAll();
                        return rc2;
                    }
                    return 0;
                }
                if (rc != 1326 && rc != 86) break;
            }
            return rc;
        }

        static bool Transient(int rc)
        {
            return rc == 53 || rc == 64 || rc == 67 || rc == 71 || rc == 1219 || rc == 1231 || rc == 1232 || rc == 1203 || rc == 59 || rc == 121;
        }

        int MapWithRetry(string password)
        {
            int rc = 0;
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                rc = MapAll(password);
                if (rc == 0) return 0;
                bool retry = Transient(rc) || (rc == 1326 && attempt == 1);
                if (!retry) break;
                Log.Write("Retrying the connection (attempt " + (attempt + 1) + ")");
                Ui.Pump(1500);
            }
            return rc;
        }

        void SendReady()
        {
            var a = SendCtl("READY\n", 8);
            Log.Write("Confirmation sent to the server -> " + (a == null ? "no answer (older server?)" : a[0]));
        }

        void DropAll()
        {
            if (letter != null) Native.WNetCancelConnection2(letter + ":", 0, true);
            if (server != null)
            {
                Native.WNetCancelConnection2(Unc(Core.CtlShareName), 0, true);
                Native.WNetCancelConnection2(Unc(Core.ShareName), 0, true);
                Native.WNetCancelConnection2(Unc("IPC$"), 0, true);
            }
        }

        static string ErrorText(int rc)
        {
            switch (rc)
            {
                case 1326:
                case 86: return L.T("ce_badcode");
                case 53:
                case 1203:
                case 1231:
                case 1232: return L.T("ce_notfound");
                case 67: return L.T("ce_noshare");
                case 71: return L.T("ce_busy");
                case 1219: return L.T("ce_1219");
                case 1909: return L.T("ce_locked");
                case 85: return L.T("ce_letter");
                default: return L.F("ce_other", rc);
            }
        }

        bool AskAdminCredentials(out string account, out string password)
        {
            account = password = null;
            using (var dlg = new AdminDialog(Zoom))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                account = dlg.AccountBox.Text.Trim();
                password = dlg.PasswordBox.Text;
            }
            return account.Length > 0 && password.Length > 0;
        }

        void Connect()
        {
            string[] parts = addrBox.Box.Text.Trim().Trim('\\').Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            server = parts.Length > 0 ? parts[0] : "";
            string code = Core.NormalizeCode(codeBox.Box.Text);
            if (server.Length == 0) { SetStatus("cst_need_addr"); return; }
            if (code == null) { SetStatus("cst_need_code"); return; }
            string account = null, password = null;
            if (asAdminBox.Checked && !AskAdminCredentials(out account, out password)) return;
            letter = Core.FreeLetter();
            if (letter == null) { SetStatus("cst_no_letter"); return; }
            connectBtn.Enabled = false;
            SetStatus("cst_connecting");
            Cursor = Cursors.WaitCursor;
            Application.DoEvents();
            SetLabel();
            Log.Write("Connecting to " + server);
            int rc = MapWithRetry(code);
            Cursor = Cursors.Default;
            if (rc != 0)
            {
                Log.Write("Connection failed: " + rc);
                RemoveLabel();
                letter = null;
                connectBtn.Enabled = true;
                SetRawStatus(ErrorText(rc));
                return;
            }
            SendReady();
            codeBox.Box.Text = "";
            isAdmin = false;
            RegisterContextMenu(letter);
            SetConnectedUi();
            SetStatus("cst_connected", letter);
            keepAlive.Start();
            if (account != null)
            {
                RequestAdmin(null, account, password);
                return;
            }
            tray.ShowBalloonTip(10000, L.F("tray_connected_title", letter), L.T("tray_connected_text"), ToolTipIcon.Info);
            OpenPath(null);
        }

        void OpenPath(string path)
        {
            if (letter == null) return;
            string target = string.IsNullOrEmpty(path) ? letter + ":\\" : path;
            Process.Start("explorer.exe", "\"" + target + "\"");
        }

        void Disconnect()
        {
            keepAlive.Stop();
            DropAll();
            RemoveLabel();
            RemoveContextMenu();
            if (direct)
            {
                Wlan.DeleteProfile();
                Wlan.ConnectProfile(previousProfile);
                direct = false;
                previousProfile = null;
            }
            letter = null;
            isAdmin = false;
            ResetUi();
        }

        void EndTransfer()
        {
            Disconnect();
            SetStatus("cst_ended");
            BringUp();
        }

        void KeepAlive()
        {
            if (busy) return;
            bool ok = false;
            try { ok = letter != null && Directory.Exists(letter + ":\\"); } catch { }
            if (!ok)
            {
                Disconnect();
                SetStatus("cst_lost");
            }
        }

        string[] SendCtl(string payload, int timeoutSec)
        {
            string ctl = Unc(Core.CtlShareName);
            string req = Path.Combine(ctl, "request.txt");
            string tmp = Path.Combine(ctl, "request.tmp");
            string res = Path.Combine(ctl, "result.txt");
            try
            {
                if (File.Exists(res)) File.Delete(res);
                File.WriteAllText(tmp, payload, Core.Utf8);
                if (File.Exists(req)) File.Delete(req);
                File.Move(tmp, req);
            }
            catch (Exception ex)
            {
                lastCtlError = ex.Message;
                return null;
            }
            var until = DateTime.Now.AddSeconds(timeoutSec);
            while (DateTime.Now < until)
            {
                Ui.Pump(250);
                try
                {
                    if (File.Exists(res))
                    {
                        var answer = File.ReadAllText(res, Core.Utf8).Split('\n').Select(x => x.Trim('\r', ' ')).ToArray();
                        File.Delete(res);
                        return answer;
                    }
                }
                catch { }
            }
            lastCtlError = null;
            return null;
        }

        bool Remap(string password)
        {
            for (int i = 0; i < 15; i++)
            {
                Ui.Pump(1000);
                int rc = MapAll(password);
                if (rc == 0) return true;
                if (rc != 1219 && rc != 85 && rc != 71 && rc != 53 && rc != 64 && rc != 67 && rc != 1231 && rc != 1232 && rc != 1203) return false;
            }
            return false;
        }

        void SetBusyUi(bool on)
        {
            busy = on;
            Cursor = on ? Cursors.WaitCursor : Cursors.Default;
            if (on) openBtn.Enabled = adminBtn.Enabled = directBtn.Enabled = disconnectBtn.Enabled = false;
        }

        void RequestAdmin(string openPath, string account, string password)
        {
            if (letter == null || isAdmin || busy) return;
            if (account == null && !AskAdminCredentials(out account, out password)) return;
            SetBusyUi(true);
            SetStatus("cst_asking");
            try
            {
                string[] answer = SendCtl("ADMIN\n" + account + "\n" + password, 20);
                if (answer == null)
                {
                    if (lastCtlError != null) SetStatus("cst_unreachable", lastCtlError);
                    else SetStatus("cst_no_answer");
                    return;
                }
                if (answer.Length < 2 || answer[0] != "OK")
                {
                    string reasonKey = answer.Length > 1 ? answer[1] : "fail_badpass";
                    Log.Write("Administrator access refused: " + reasonKey);
                    string why = L.T(reasonKey);
                    if (reasonKey == "fail_badpass" && account.Contains("@")) why += "\n" + L.T("fail_msa_hint");
                    int left;
                    if (reasonKey != "fail_locked" && answer.Length > 2 && int.TryParse(answer[2], out left))
                    {
                        why += " " + (left > 0 ? L.F("fail_left", left) : L.T("fail_none_left"));
                    }
                    SetStatus("cst_refused", why);
                    return;
                }
                SetStatus("cst_reconnecting");
                keepAlive.Stop();
                DropAll();
                if (!Remap(answer[1]))
                {
                    Log.Write("Reconnection with administrator rights failed");
                    Disconnect();
                    SetStatus("cst_reconnect_failed", L.T("dw_lost"));
                    return;
                }
                SendReady();
                Log.Write("Connected with administrator rights");
                isAdmin = true;
                SetStatus("cst_connected_admin", letter);
                tray.ShowBalloonTip(6000, L.T("tray_admin_title"), L.F("tray_admin_text", letter), ToolTipIcon.Warning);
                OpenPath(openPath);
            }
            finally
            {
                SetBusyUi(false);
                if (letter != null)
                {
                    SetConnectedUi();
                    keepAlive.Start();
                }
            }
        }

        void SwitchToDirect()
        {
            if (letter == null || direct || busy) return;
            if (!Wlan.HasWifi())
            {
                SetStatus("cst_dw_failed", L.T("dw_nowifi"));
                return;
            }
            keepAlive.Stop();
            SetBusyUi(true);
            string boxIp = server;
            string previous = Wlan.CurrentProfile();
            string failure = null;
            bool mapped = true;
            try
            {
                foreach (string band in new[] { "6", "5" })
                {
                    SetStatus("cst_dw_asking", band + " GHz");
                    Log.Write("Asking the server for a direct Wi-Fi at " + band + " GHz");
                    string[] a = SendCtl("HOTSPOT\n" + band, 90);
                    if (a == null)
                    {
                        failure = L.T("dw_lost");
                        break;
                    }
                    if (a[0] != "OK" || a.Length < 7)
                    {
                        failure = L.F("dw_server_failed", a.Length > 1 ? a[1] : "?");
                        if (band == "6") continue;
                        break;
                    }
                    string pw = a[1], ssid = a[2], pass = a[3], got = a[4], auth = a[5];
                    Log.Write("Server created the direct Wi-Fi: " + got + " GHz, auth " + auth + (a.Length > 6 && a[6] == "1" ? ", 6 GHz refused by the server" : ""));
                    SetStatus("cst_dw_looking", ssid, got + " GHz");
                    int seen = Wlan.WaitForSsid(ssid, 20);
                    if (seen == 5)
                    {
                        failure = L.T("dw_location");
                        break;
                    }
                    if (seen != 0)
                    {
                        failure = L.T("dw_notseen");
                        if (got == "6") continue;
                        break;
                    }
                    SetStatus("cst_dw_joining", ssid);
                    DropAll();
                    mapped = false;
                    bool joined = Wlan.Join(ssid, pass, auth == "2") && Wlan.WaitForIp(true, 45);
                    Log.Write("Join the direct Wi-Fi -> " + (joined ? "connected" : "failed"));
                    if (joined)
                    {
                        RemoveLabel();
                        server = "192.168.137.1";
                        SetLabel();
                        if (Remap(pw))
                        {
                            SendReady();
                            Log.Write("Connected through direct Wi-Fi " + got + " GHz");
                            mapped = true;
                            direct = true;
                            directBand = got;
                            previousProfile = previous;
                            failure = null;
                            break;
                        }
                    }
                    failure = L.T("dw_join_failed");
                    SetStatus("cst_dw_back");
                    Wlan.DeleteProfile();
                    Wlan.ConnectProfile(previous);
                    Wlan.WaitForIp(false, 30);
                    RemoveLabel();
                    server = boxIp;
                    SetLabel();
                    mapped = Remap(pw);
                    if (mapped) SendReady();
                    if (!mapped)
                    {
                        failure = L.T("dw_lost");
                        break;
                    }
                    if (got == "6") continue;
                    break;
                }
            }
            finally
            {
                SetBusyUi(false);
            }
            if (!mapped)
            {
                Disconnect();
                SetStatus("cst_reconnect_failed", failure ?? L.T("dw_lost"));
                return;
            }
            SetConnectedUi();
            keepAlive.Start();
            if (direct)
            {
                SetStatus("cst_dw_done", directBand + " GHz", letter);
                OpenPath(null);
            }
            else
            {
                SetStatus("cst_dw_failed", failure ?? "?");
            }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            string forcedLang = null;
            var rest = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) forcedLang = args[++i];
                else rest.Add(args[i]);
            }
            L.Load(forcedLang);
            Theme.Init();
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string mode = rest.Count > 0 ? rest[0].ToLowerInvariant() : null;
            if (mode == "--open-admin")
            {
                if (rest.Count > 1) ClientForm.SendOpenAdmin(rest[1]);
                return;
            }
            var themeTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            themeTimer.Tick += delegate
            {
                bool dark = Theme.ReadSystemDark();
                if (dark == Theme.Dark) return;
                Theme.SetDark(dark);
                foreach (Form f in Application.OpenForms) Theme.Apply(f);
            };
            themeTimer.Start();
            if (mode == null)
            {
                using (var start = new StartForm())
                {
                    start.ShowDialog();
                    mode = start.Choice;
                }
            }
            if (mode == "--server")
            {
                if (Core.IsAdmin()) Log.Init("server");
                if (!Core.IsAdmin())
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--server --lang " + L.Code) { UseShellExecute = true, Verb = "runas" });
                    }
                    catch (Win32Exception)
                    {
                        MessageBox.Show(L.T("msg_need_admin"), "PontLAN", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    return;
                }
                bool created;
                using (var mutex = new Mutex(true, @"Global\PontLAN-Server", out created))
                {
                    if (!created)
                    {
                        MessageBox.Show(L.T("msg_already"), "PontLAN", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    Core.Cleanup();
                    Application.Run(new ServerForm());
                }
            }
            else if (mode == "--client")
            {
                Log.Init("receiver");
                Application.Run(new ClientForm());
            }
        }
    }
}
