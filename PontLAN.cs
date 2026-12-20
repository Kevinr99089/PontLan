using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Drawing;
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
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.5.0.0")]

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
            if (slash > 0)
            {
                string dom = account.Substring(0, slash);
                string name = account.Substring(slash + 1);
                if (dom == "." || string.Equals(dom, Environment.MachineName, StringComparison.OrdinalIgnoreCase)) dom = ".";
                attempts.Add(new[] { name, dom });
            }
            else if (account.Contains("@"))
            {
                attempts.Add(new[] { account, null });
                attempts.Add(new[] { account, "MicrosoftAccount" });
            }
            else
            {
                attempts.Add(new[] { account, "." });
            }
            foreach (int logonType in new[] { 3, 2 })
            {
                foreach (var a in attempts)
                {
                    IntPtr token;
                    if (!Native.LogonUser(a[0], a[1], password, logonType, 0, out token)) continue;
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
            { "app_question", new[] { "What do you want to do on this PC?", "Que voulez-vous faire sur ce PC ?" } },
            { "start_server", new[] { "Share this PC  (server)", "Partager ce PC  (serveur)" } },
            { "start_client", new[] { "Connect to a PC  (receiver)", "Se connecter à un PC  (receveur)" } },
            { "language", new[] { "Language", "Langue" } },

            { "srv_title", new[] { "PontLAN - Server", "PontLAN - Serveur" } },
            { "srv_folder", new[] { "Folder or drive to share", "Dossier ou disque à partager" } },
            { "srv_browse", new[] { "Browse...", "Parcourir..." } },
            { "srv_readonly", new[] { "Read-only (receiver can copy, not move or delete)", "Lecture seule (copier oui, déplacer ou supprimer non)" } },
            { "srv_compress", new[] { "Compression (helps documents, not photos/videos)", "Compression (utile pour documents, pas photos/vidéos)" } },
            { "srv_start", new[] { "Start sharing", "Démarrer le partage" } },
            { "srv_hotspot_on", new[] { "Create direct Wi-Fi (hotspot)", "Créer un Wi-Fi direct (point d'accès)" } },
            { "srv_hotspot_off", new[] { "Stop direct Wi-Fi", "Arrêter le Wi-Fi direct" } },
            { "srv_hotspot_busy", new[] { "Working on the direct Wi-Fi...", "Wi-Fi direct en cours..." } },
            { "srv_hotspot_info", new[] { "Direct Wi-Fi: {0}    Password: {1}    ({2})", "Wi-Fi direct : {0}    Mot de passe : {1}    ({2})" } },
            { "srv_addr", new[] { "Address of this PC (the receiver picks one)", "Adresse de ce PC (le receveur en choisit une)" } },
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
            { "cli_asadmin", new[] { "Connect as administrator of the server", "Se connecter en administrateur du serveur" } },
            { "cli_connect", new[] { "Connect", "Se connecter" } },
            { "cli_open", new[] { "Open drive", "Ouvrir le lecteur" } },
            { "cli_admin", new[] { "Administrator access...", "Accès administrateur..." } },
            { "cli_hint", new[] { "Access denied on a folder? Right-click it > Show more options > Open with administrator access.  Or click Administrator access below.", "Accès refusé sur un dossier ? Clic droit dessus > Afficher plus d'options > Ouvrir avec l'accès administrateur.  Ou cliquez sur Accès administrateur ci-dessous." } },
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
            { "fail_none_left", new[] { "No attempts left, the server stopped sharing.", "Plus d'essai, le serveur a arrêté le partage." } },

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
            { "adm_warn", new[] { "Type an administrator account of the SERVER PC. While connected, this PC will have full administrator rights over the server's files.", "Saisissez un compte administrateur du PC SERVEUR. Pendant la connexion, ce PC aura tous les droits administrateur sur les fichiers du serveur." } },
            { "adm_account", new[] { "Account (name, or e-mail for a Microsoft account)", "Compte (nom, ou e-mail pour un compte Microsoft)" } },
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

        public static ComboBox NewPicker(Action changed)
        {
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            combo.Items.Add("English");
            combo.Items.Add("Français");
            combo.SelectedIndex = Fr ? 1 : 0;
            combo.SelectedIndexChanged += delegate
            {
                Set(combo.SelectedIndex == 1);
                changed();
            };
            return combo;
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
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false;
            f.Font = new Font("Segoe UI", 9.75F);
            try { f.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        }

        public static void Done(Form f)
        {
            f.ResumeLayout(false);
            f.PerformLayout();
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

    class StartForm : Form
    {
        public string Choice;
        Label title, langLabel;
        Button server, client;

        public StartForm()
        {
            Ui.Setup(this, 420, 265);
            Text = "PontLAN";
            title = Ui.Add(this, new Label(), 20, 18, 380, 25);
            title.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            server = Ui.Add(this, new Button(), 20, 55, 380, 65);
            client = Ui.Add(this, new Button(), 20, 135, 380, 65);
            server.Font = client.Font = new Font("Segoe UI", 11F);
            langLabel = Ui.Add(this, new Label(), 20, 225, 200, 22);
            Ui.Add(this, L.NewPicker(ApplyTexts), 250, 221, 150, 26);
            server.Click += delegate { Choice = "--server"; Close(); };
            client.Click += delegate { Choice = "--client"; Close(); };
            ApplyTexts();
            Ui.Done(this);
        }

        void ApplyTexts()
        {
            title.Text = L.T("app_question");
            server.Text = L.T("start_server");
            client.Text = L.T("start_client");
            langLabel.Text = L.T("language") + " / " + (L.Fr ? "Language" : "Langue");
        }
    }

    class ServerForm : Form
    {
        Label folderLabel, addrCaption, codeCaption, addrLabel, hotspotLabel, codeLabel, statusLabel;
        TextBox folderBox;
        Button browseBtn, startBtn, hotspotBtn, stopBtn;
        ComboBox bandBox;
        CheckBox readOnlyBox, compressBox;
        System.Windows.Forms.Timer timer;
        string state = "Idle";
        DateTime deadline, lastSeen, okTime, stopAt;
        int failures, ticks;
        string pendingStopKey, statusKey, note;
        object[] statusArgs = new object[0];
        List<string[]> addresses = new List<string[]>();
        HotspotInfo hotspot;
        bool hotspotBusy, inTick, adminMode;
        DateTime switchTime;

        public ServerForm()
        {
            Ui.Setup(this, 480, 540);
            folderLabel = Ui.Add(this, new Label(), 20, 15, 310, 22);
            Ui.Add(this, L.NewPicker(ApplyTexts), 340, 11, 120, 26);
            folderBox = Ui.Add(this, new TextBox(), 20, 40, 340, 26);
            folderBox.ReadOnly = true;
            browseBtn = Ui.Add(this, new Button(), 370, 38, 90, 30);
            readOnlyBox = Ui.Add(this, new CheckBox(), 20, 74, 440, 24);
            compressBox = Ui.Add(this, new CheckBox(), 20, 98, 440, 24);
            startBtn = Ui.Add(this, new Button(), 20, 128, 440, 42);
            hotspotBtn = Ui.Add(this, new Button(), 20, 176, 300, 34);
            bandBox = Ui.Add(this, new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 330, 181, 130, 26);
            bandBox.Items.Add("5 GHz");
            bandBox.Items.Add("6 GHz (Wi-Fi 6E)");
            bandBox.SelectedIndex = Hotspot.LoadSixGhz() ? 1 : 0;
            bandBox.SelectedIndexChanged += delegate { Hotspot.SaveSixGhz(bandBox.SelectedIndex == 1); };
            addrCaption = Ui.Add(this, new Label(), 20, 218, 440, 22);
            addrLabel = Ui.Add(this, new Label(), 20, 240, 440, 56);
            addrLabel.Font = new Font("Consolas", 10.5F);
            hotspotLabel = Ui.Add(this, new Label(), 20, 298, 440, 38);
            hotspotLabel.ForeColor = Color.FromArgb(0, 90, 158);
            codeCaption = Ui.Add(this, new Label(), 20, 340, 440, 22);
            codeLabel = Ui.Add(this, new Label(), 20, 362, 440, 52);
            codeLabel.Font = new Font("Consolas", 26F, FontStyle.Bold);
            statusLabel = Ui.Add(this, new Label(), 20, 418, 440, 64);
            stopBtn = Ui.Add(this, new Button(), 20, 488, 440, 40);
            Ui.Done(this);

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
            folderLabel.Text = L.T("srv_folder");
            browseBtn.Text = L.T("srv_browse");
            readOnlyBox.Text = L.T("srv_readonly");
            compressBox.Text = L.T("srv_compress");
            startBtn.Text = L.T("srv_start");
            hotspotBtn.Text = hotspotBusy ? L.T("srv_hotspot_busy") : L.T(hotspot != null ? "srv_hotspot_off" : "srv_hotspot_on");
            addrCaption.Text = L.T("srv_addr");
            codeCaption.Text = L.T("srv_code");
            stopBtn.Text = L.T("srv_end");
            RenderAddresses();
            RenderHotspot();
            RenderStatus();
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
            statusLabel.Text = text;
        }

        void RenderAddresses()
        {
            if (state == "Idle" || addresses.Count == 0)
            {
                addrLabel.Text = state == "Idle" ? "-" : Environment.MachineName;
                return;
            }
            addrLabel.Text = string.Join("\n", addresses.Select(a => a[0].PadRight(16) + L.T(a[1])).ToArray());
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
            codeLabel.Text = "----" + "-" + "----" + "-" + "----";
            codeLabel.ForeColor = SystemColors.ControlText;
            statusLabel.ForeColor = SystemColors.ControlText;
            note = null;
            RenderAddresses();
        }

        void Browse()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = L.T("dlg_browse");
                dlg.ShowNewFolderButton = false;
                if (dlg.ShowDialog(this) == DialogResult.OK) folderBox.Text = dlg.SelectedPath;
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
            string folder = folderBox.Text;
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
                note = compress && !compressed ? "st_nocompress" : null;
                state = "Waiting";
                RefreshAddresses();
                codeLabel.Text = code;
                deadline = DateTime.Now.AddMinutes(Core.CodeRotateMinutes);
                failures = 0;
                adminMode = false;
                pendingStopKey = null;
                stopBtn.Enabled = true;
                timer.Start();
                Tick();
            }
            catch (Exception ex)
            {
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
            codeLabel.ForeColor = SystemColors.GrayText;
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
            if (cmd != "ADMIN") return;
            string account = lines.Length > 1 ? lines[1].Trim('\r') : "";
            string password = lines.Length > 2 ? lines[2].Trim('\r') : "";
            string reason;
            if (!Core.ValidateAdmin(account, password, out reason))
            {
                failures++;
                int left = 3 - failures;
                WriteResult("FAIL", reason, left.ToString());
                if (left <= 0)
                {
                    pendingStopKey = "st_too_many";
                    stopAt = DateTime.Now.AddSeconds(4);
                }
                return;
            }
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
                    WriteResult("FAIL", info.Error, "");
                    return;
                }
                hotspot = info;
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

        void Tick()
        {
            if (inTick) return;
            inTick = true;
            try { TickCore(); }
            finally { inTick = false; }
        }

        void TickCore()
        {
            if (pendingStopKey != null)
            {
                if (DateTime.Now >= stopAt) StopSharing(pendingStopKey);
                return;
            }
            if (++ticks % 5 == 0 && state != "Idle") RefreshAddresses();
            var sessions = Core.GetSessions();
            switch (state)
            {
                case "Waiting":
                    if (sessions.Count > 0)
                    {
                        state = "Connected";
                        lastSeen = DateTime.Now;
                        BurnCode();
                        SetStatus("st_connected", sessions[0].Client);
                    }
                    else
                    {
                        if (DateTime.Now >= deadline)
                        {
                            string fresh = Core.NewCode();
                            Core.SetPassword(fresh);
                            codeLabel.Text = fresh;
                            deadline = DateTime.Now.AddMinutes(Core.CodeRotateMinutes);
                        }
                        var left = deadline - DateTime.Now;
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
                        state = "Connected";
                        lastSeen = DateTime.Now;
                        BurnCode();
                        try { Core.DropRemoteAdmin(); } catch { }
                        adminMode = true;
                        statusLabel.ForeColor = Color.Firebrick;
                        SetStatus("st_connected_admin", sessions[0].Client);
                    }
                    else if (since > 60)
                    {
                        StopSharing("st_no_return");
                    }
                    break;
                case "Switching":
                    HandleControlRequest();
                    if (state != "Switching") break;
                    double sw = (DateTime.Now - switchTime).TotalSeconds;
                    var newer = sessions.Where(x => x.Seconds <= sw + 2).ToList();
                    if (newer.Count > 0 || (sw > 120 && sessions.Count > 0))
                    {
                        state = "Connected";
                        lastSeen = DateTime.Now;
                        BurnCode();
                        if (adminMode) { try { Core.DropRemoteAdmin(); } catch { } }
                        string who = (newer.Count > 0 ? newer[0] : sessions[0]).Client;
                        SetStatus(adminMode ? "st_connected_admin" : "st_connected", who);
                    }
                    else if (sw > 120)
                    {
                        StopSharing("st_receiver_left");
                    }
                    break;
            }
        }
    }

    class AdminDialog : Form
    {
        public TextBox AccountBox, PasswordBox;

        public AdminDialog()
        {
            Ui.Setup(this, 400, 270);
            Text = L.T("adm_title");
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            var warn = Ui.Add(this, new Label(), 20, 12, 360, 55);
            warn.Text = L.T("adm_warn");
            warn.ForeColor = Color.Firebrick;
            Ui.Add(this, new Label(), 20, 72, 360, 22).Text = L.T("adm_account");
            AccountBox = Ui.Add(this, new TextBox(), 20, 95, 360, 26);
            Ui.Add(this, new Label(), 20, 130, 360, 22).Text = L.T("adm_password");
            PasswordBox = Ui.Add(this, new TextBox(), 20, 153, 360, 26);
            PasswordBox.UseSystemPasswordChar = true;
            var ok = Ui.Add(this, new Button(), 150, 215, 120, 35);
            ok.Text = L.T("adm_ok");
            var cancel = Ui.Add(this, new Button(), 280, 215, 100, 35);
            cancel.Text = L.T("adm_cancel");
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok;
            CancelButton = cancel;
            Ui.Done(this);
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
                    if (rc == 5) return 5;
                    if (rc != 0) continue;
                    try
                    {
                        int count = Marshal.ReadInt32(list);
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
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit(20000);
                    return p.HasExited ? p.ExitCode : -1;
                }
            }
            catch
            {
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

    class ClientForm : Form
    {
        const string VerbKey = @"Software\Classes\Directory\shell\PontLANAdmin";
        const int CopyDataId = 0x504C;
        static readonly string[] Titles = { "PontLAN - Receiver", "PontLAN - Receveur" };

        Label addrCaption, codeCaption, statusLabel, hintLabel;
        TextBox addrBox, codeBox;
        CheckBox asAdminBox;
        Button connectBtn, openBtn, adminBtn, disconnectBtn;
        NotifyIcon tray;
        ToolStripMenuItem trayOpen, trayAdmin, trayEnd;
        System.Windows.Forms.Timer keepAlive;
        string letter, server, labelKey, statusKey, lastCtlError, previousProfile, directBand;
        object[] statusArgs = new object[0];
        bool isAdmin, direct, busy;
        Button directBtn;

        public ClientForm()
        {
            Ui.Setup(this, 440, 486);
            addrCaption = Ui.Add(this, new Label(), 20, 15, 270, 22);
            Ui.Add(this, L.NewPicker(ApplyTexts), 300, 11, 120, 26);
            addrBox = Ui.Add(this, new TextBox(), 20, 40, 400, 30);
            addrBox.Font = new Font("Consolas", 13F);
            codeCaption = Ui.Add(this, new Label(), 20, 78, 400, 22);
            codeBox = Ui.Add(this, new TextBox(), 20, 101, 400, 36);
            codeBox.Font = new Font("Consolas", 18F, FontStyle.Bold);
            codeBox.CharacterCasing = CharacterCasing.Upper;
            codeBox.MaxLength = 14;
            asAdminBox = Ui.Add(this, new CheckBox(), 20, 145, 400, 24);
            connectBtn = Ui.Add(this, new Button(), 20, 175, 400, 40);
            statusLabel = Ui.Add(this, new Label(), 20, 222, 400, 50);
            hintLabel = Ui.Add(this, new Label(), 20, 276, 400, 60);
            hintLabel.BackColor = Color.FromArgb(255, 243, 205);
            hintLabel.ForeColor = Color.FromArgb(102, 77, 3);
            hintLabel.Padding = new Padding(6);
            hintLabel.Visible = false;
            openBtn = Ui.Add(this, new Button(), 20, 344, 195, 38);
            adminBtn = Ui.Add(this, new Button(), 225, 344, 195, 38);
            adminBtn.Font = new Font("Segoe UI", 9.75F, FontStyle.Bold);
            directBtn = Ui.Add(this, new Button(), 20, 390, 400, 38);
            disconnectBtn = Ui.Add(this, new Button(), 20, 436, 400, 38);
            AcceptButton = connectBtn;
            Ui.Done(this);

            tray = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, Visible = false, Text = "PontLAN" };
            var menu = new ContextMenuStrip();
            trayOpen = new ToolStripMenuItem("", null, delegate { OpenPath(null); });
            trayAdmin = new ToolStripMenuItem("", null, delegate { if (letter != null && !isAdmin && !busy) RequestAdmin(null, null, null); });
            trayEnd = new ToolStripMenuItem("", null, delegate { EndTransfer(); });
            menu.Items.AddRange(new ToolStripItem[] { trayOpen, trayAdmin, trayEnd });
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
            addrCaption.Text = L.T("cli_addr");
            codeCaption.Text = L.T("srv_code");
            asAdminBox.Text = L.T("cli_asadmin");
            connectBtn.Text = L.T("cli_connect");
            hintLabel.Text = L.T("cli_hint");
            openBtn.Text = trayOpen.Text = L.T("cli_open");
            adminBtn.Text = trayAdmin.Text = L.T("cli_admin");
            disconnectBtn.Text = trayEnd.Text = L.T("srv_end");
            directBtn.Text = L.T("cli_direct");
            RenderStatus();
            if (letter != null) RegisterContextMenu(letter);
        }

        void SetStatus(string key, params object[] args)
        {
            statusKey = key;
            statusArgs = args ?? new object[0];
            RenderStatus();
        }

        void SetRawStatus(string text)
        {
            statusKey = null;
            statusArgs = new object[] { text };
            RenderStatus();
        }

        void RenderStatus()
        {
            statusLabel.Text = statusKey == null ? (statusArgs.Length > 0 ? statusArgs[0].ToString() : "") : L.F(statusKey, statusArgs);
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
            addrBox.Enabled = codeBox.Enabled = connectBtn.Enabled = asAdminBox.Enabled = true;
            openBtn.Enabled = adminBtn.Enabled = disconnectBtn.Enabled = directBtn.Enabled = false;
            hintLabel.Visible = false;
            statusLabel.ForeColor = SystemColors.ControlText;
            tray.Visible = false;
        }

        void SetConnectedUi()
        {
            addrBox.Enabled = codeBox.Enabled = connectBtn.Enabled = asAdminBox.Enabled = false;
            openBtn.Enabled = disconnectBtn.Enabled = true;
            adminBtn.Enabled = trayAdmin.Enabled = !isAdmin;
            directBtn.Enabled = !direct;
            hintLabel.Visible = !isAdmin;
            string tip = "PontLAN - " + letter + ": (" + server + ")" + (isAdmin ? " ADMIN" : "");
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            tray.Visible = true;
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
            int rc = 0;
            foreach (string user in new[] { server + "\\" + Core.UserName, Core.UserName })
            {
                rc = Native.WNetAddConnection2(new Native.NETRESOURCE { dwType = 1, lpLocalName = letter + ":", lpRemoteName = Unc(Core.ShareName) }, password, user, 0);
                if (rc == 0)
                {
                    Native.WNetAddConnection2(new Native.NETRESOURCE { dwType = 1, lpRemoteName = Unc(Core.CtlShareName) }, password, user, 0);
                    return 0;
                }
                if (rc != 1326 && rc != 86) break;
            }
            return rc;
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
            using (var dlg = new AdminDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                account = dlg.AccountBox.Text.Trim();
                password = dlg.PasswordBox.Text;
            }
            return account.Length > 0 && password.Length > 0;
        }

        void Connect()
        {
            string[] parts = addrBox.Text.Trim().Trim('\\').Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            server = parts.Length > 0 ? parts[0] : "";
            string code = Core.NormalizeCode(codeBox.Text);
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
            int rc = MapAll(code);
            Cursor = Cursors.Default;
            if (rc != 0)
            {
                RemoveLabel();
                letter = null;
                connectBtn.Enabled = true;
                SetRawStatus(ErrorText(rc));
                return;
            }
            codeBox.Text = "";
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
                    string why = L.T(answer.Length > 1 ? answer[1] : "fail_badpass");
                    int left;
                    if (answer.Length > 2 && int.TryParse(answer[2], out left))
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
                    Disconnect();
                    SetStatus("cst_reconnect_failed", L.T("dw_lost"));
                    return;
                }
                isAdmin = true;
                statusLabel.ForeColor = Color.Firebrick;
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
                    if (Wlan.Join(ssid, pass, auth == "2") && Wlan.WaitForIp(true, 45))
                    {
                        RemoveLabel();
                        server = "192.168.137.1";
                        SetLabel();
                        if (Remap(pw))
                        {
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
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string mode = rest.Count > 0 ? rest[0].ToLowerInvariant() : null;
            if (mode == "--open-admin")
            {
                if (rest.Count > 1) ClientForm.SendOpenAdmin(rest[1]);
                return;
            }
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
                Application.Run(new ClientForm());
            }
        }
    }
}
