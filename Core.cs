using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;
using Map=System.Collections.Generic.Dictionary<string,object>;
using static Util;

sealed class Hint:Exception {public Hint(string v):base(v){}}
static class Util {
    internal const string Tag="SkyVoiceTray",Legacy="SkyVoice22";
    internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"io.github.clash-verge-rev.clash-verge-rev");
    internal static readonly string Config=Path.Combine(Root,"clash-verge.yaml");
    internal static readonly string CorePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Clash Verge","verge-mihomo.exe");
    internal static readonly UTF8Encoding UTF=new UTF8Encoding(false,true);
    internal static void Need(bool v,string msg){if(!v)throw new Hint(msg);}
    internal static string Explain(Exception x){
        if(x is Hint)return x.Message;
        if(x is UnauthorizedAccessException)return "没有读取 Clash 服务或配置的权限。";
        if(x is IOException || x is TimeoutException)return "Clash 暂时无法响应，请检查服务模式。";
        return "操作未完成，请检查 Clash 与订阅。("+x.GetType().Name+")";
    }
    internal static string Resource(string path){
        using(var r=new StreamReader(typeof(Util).Assembly.GetManifestResourceStream(path),UTF))return r.ReadToEnd();
    }
    internal static string[] Nets=Resource("voice.txt").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
    internal static readonly HashSet<uint> Known=new HashSet<uint>(Nets.Select(ip=>Addr(IPAddress.Parse(ip.Split('/')[0]))));
    internal static uint Addr(IPAddress ip){return (uint)IPAddress.NetworkToHostOrder(BitConverter.ToInt32(ip.GetAddressBytes(),0));}
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=32*1024*1024,RecursionLimit=100};}
    internal static string J(object x){return Json().Serialize(x);}
    internal static Map Parse(string s){return Json().DeserializeObject(s) as Map;}
    internal static object Item(this Map m,string k){object x;return m!=null&&m.TryGetValue(k,out x)?x:null;}
    internal static string S(this Map m,string k){return Convert.ToString(m.Item(k))??"";}
    internal static bool B(this Map m,string k){return true.Equals(m.Item(k));}
    internal static Map D(this Map m,string k){return m.Item(k) as Map;}
    internal static object[] A(this Map m,string k){return m.Item(k) as object[]??Array.Empty<object>();}
    internal static IEnumerable<string> Strings(this Map m,string k){return m.A(k).OfType<string>();}
    internal static string CurrentFile(){
        var f=new FileInfo(Config);
        Need(f.Exists && f.Length>50 && f.Length<24000000,"找不到 Clash Verge 的有效运行配置。");
        using(var r=new StreamReader(new FileStream(Config,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete),UTF))
           return r.ReadToEnd().Replace("\r\n","\n");
    }
    internal static long Stamp(){return File.GetLastWriteTimeUtc(Config).Ticks;}
    internal static void CheckCore(){
        Need(File.Exists(CorePath),"请先安装 Clash Verge 并启用服务模式。");
        Need(Known.Count==859&&Nets.Length==859&&Nets.All(x=>x.EndsWith("/32")),"内置地址清单不完整。");
    }
}

// Only talk to the installed service's local child, never to a controller URL from a subscription.
sealed class LocalApi {
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(SafePipeHandle h,out uint pid);
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerSessionId(SafePipeHandle h,out uint session);
    public readonly uint Pid;
    readonly string pipe;
    static string Find(){
        var names=Directory.GetFiles(@"\\.\pipe\","verge-mihomo-production-*").Select(Path.GetFileName)
            .Where(n=>System.Text.RegularExpressions.Regex.IsMatch(n,@"^verge-mihomo-production-[a-fA-F0-9-]+$")).ToList();
        Need(names.Count==1,"请启动 Clash Verge 并打开服务模式。");
        return names[0];
    }
    NamedPipeClientStream Connect(out uint owner){
        var p=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
        try{
            p.Connect(1800);
            uint session;
            Need(GetNamedPipeServerProcessId(p.SafePipeHandle,out owner)&&owner>0&&
                 GetNamedPipeServerSessionId(p.SafePipeHandle,out session)&&session==0,"请在 Clash Verge 中开启服务模式。");
            return p;
        }catch{p.Dispose();throw;}
    }
    static ManagementObject First(string q){
        using(var w=new ManagementObjectSearcher(q))
        using(var rows=w.Get()){
            foreach(ManagementObject o in rows)return o;
        }
        throw new Hint("未找到 Clash Verge 服务，检查服务模式。");
    }
    public LocalApi(){
        CheckCore();pipe=Find();uint id;
        using(Connect(out id)){}
        Pid=id;
        using(var sv=First("SELECT State,ProcessId,PathName FROM Win32_Service WHERE Name='clash_verge_service'"))
        using(var child=First("SELECT Name,ParentProcessId,SessionId FROM Win32_Process WHERE ProcessId="+Pid)){
            string expected=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"clash-verge-service","bin","clash-verge-service.exe");
            Need((string)sv["State"]=="Running"&&string.Equals(sv["PathName"].ToString().Trim('"'),expected,StringComparison.OrdinalIgnoreCase)
             && Convert.ToUInt32(child["ParentProcessId"])==Convert.ToUInt32(sv["ProcessId"]) && (string)child["Name"]=="verge-mihomo.exe"
             && Convert.ToInt32(child["SessionId"])==0,"无法确认 Clash Verge 服务身份，未更改配置。");
        }
        Need(Get("/version").S("version").StartsWith("v1."),"当前 Mihomo 版本尚未支持。");
    }
    public Map Get(string path){return Parse(Request("GET",path,null));}
    public void Reload(string yaml){Request("PUT","/configs?force=false",new {payload=yaml});}
    public void Enable(bool on){Request("PATCH","/configs",new {tun=new {enable=on}});}
    public void Select(string group,string value){Request("PUT","/proxies/"+Uri.EscapeDataString(group),new {name=value});}
    public Map Proxies(){return Get("/proxies").D("proxies");}
    public Map[] Rules(){return Get("/rules").A("rules").Cast<Map>().ToArray();}
    static string Line(Stream s){
        var a=new StringBuilder(); int c;
        while((c=s.ReadByte())>=0){if(c==10)return a.ToString();if(c!=13)a.Append((char)c);if(a.Length>16384)break;}
        throw new IOException();
    }
    static void ReadN(Stream r,MemoryStream dst,int n){
        if(n<0||dst.Length+n>33554432)throw new IOException();
        byte[] b=new byte[16384];
        while(n>0){int k=r.Read(b,0,Math.Min(n,b.Length));if(k<1)throw new IOException();dst.Write(b,0,k);n-=k;}
    }
    string Request(string method,string path,object body){
        byte[] b=body==null?Array.Empty<byte>():UTF.GetBytes(J(body));
        uint owner;
        using(var p=Connect(out owner))
        using(var timeout=new Timer(_=>{try{p.Dispose();}catch{}},null,method=="GET"?6500:16000,Timeout.Infinite)){
            Need(Pid==owner,"Clash 服务已重启，正在重新识别。");
            var h=Encoding.ASCII.GetBytes(method+" "+path+" HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\nContent-Type: application/json\r\nContent-Length: "+b.Length+"\r\n\r\n");
            p.Write(h,0,h.Length);if(b.Length>0)p.Write(b,0,b.Length);p.Flush();
            using(var r=new BufferedStream(p,32768))
            using(var dst=new MemoryStream()){
                var status=Line(r).Split(' ')[1];
                bool chunks=false;int len=-1;
                for(;;){var l=Line(r).ToLowerInvariant();if(l=="")break;
                    if(l.StartsWith("content-length:"))len=int.Parse(l.Substring(15).Trim());
                    if(l.StartsWith("transfer-encoding:")&&l.Contains("chunked"))chunks=true;}
                Need(status=="200"||status=="204","Clash 未接受操作（HTTP "+status+"）。");
                if(status=="204"||method!="GET")return "";
                if(chunks){
                    for(;;){int n=Convert.ToInt32(Line(r).Split(';')[0],16);if(n==0)break;ReadN(r,dst,n);Line(r);}
                }else ReadN(r,dst,len);
                return UTF.GetString(dst.GetBuffer(),0,(int)dst.Length);
            }
        }
    }
}
static class Routes {
    [DllImport("iphlpapi.dll")]static extern int GetIpForwardTable2(ushort family,out IntPtr p);
    [DllImport("iphlpapi.dll")]static extern void FreeMibTable(IntPtr p);
    [DllImport("iphlpapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int ConvertInterfaceAliasToLuid(string alias,out ulong luid);
    [DllImport("iphlpapi.dll")]static extern int ConvertInterfaceLuidToIndex(ref ulong luid,out uint idx);
    internal static int Index(string tag){
        ulong l;uint id;
        return ConvertInterfaceAliasToLuid(tag,out l)==0&&ConvertInterfaceLuidToIndex(ref l,out id)==0?(int)id:-1;
    }
    internal static uint Mask(int n){return n==0?0:uint.MaxValue<<(32-n);}
    internal static int Verify(bool active,int expectedDefault=0){
        int idx=Index(Tag),def=0;IntPtr p;var found=new HashSet<uint>();
        Need(active?idx>0:idx<0,active?"临时网卡还未就绪。":"发现同名虚拟网卡，请先恢复。");
        Need(GetIpForwardTable2(0,out p)==0,"无法读取 Windows 路由表。");
        try{
            int count=Marshal.ReadInt32(p);
            Need(count>0&&count<100000,"路由表异常。");
            for(int j=0;j<count;j++){
                IntPtr row=IntPtr.Add(p,8+j*104);int i=Marshal.ReadInt32(row,8),f=Marshal.ReadInt16(row,12),n=Marshal.ReadByte(row,40);
                if(n==0){Need(i!=idx&&def==0&&f==2,"默认路由并非单一 IPv4 出口，已停止。");def=i;continue;}
                if(f==23){
                    int b=Marshal.ReadByte(row,20),c=Marshal.ReadByte(row,21);
                    Need(i!=idx||b==255||(b==254&&(c&192)==128),"出现额外的 IPv6 路由。");continue;
                }
                Need(f==2&&n<=32,"未知网络路由格式。");
                uint a=(uint)IPAddress.NetworkToHostOrder(Marshal.ReadInt32(row,16)),mask=Mask(n);
                if(i==idx){
                    if((a>>28)==14||a==uint.MaxValue||a>>16==0xa9fe||(a>>16==0xc612&&n>=30))continue;
                    Need(n>=23,"临时路由范围过大。");
                    for(int k=0;k<(1<<(32-n));k++){
                        uint z=(uint)(a+k);Need(Known.Contains(z),"临时路由超出实时地址清单。");found.Add(z);
                    }
                }else if(n==32)Need(!Known.Contains(a),"实时地址已有其他专用路由。");
                else if((a>>28)!=14)Need(!Known.Any(v=>(v&mask)==(a&mask)),"实时地址与现有路由冲突。");
            }
        } finally{FreeMibTable(p);}
        Need(def!=0&&(expectedDefault==0||def==expectedDefault),"默认网络已切换。");
        Need(!active||found.Count==Known.Count,"实时目标路由未完整生效。");
        return def;
    }
}
