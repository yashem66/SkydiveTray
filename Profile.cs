using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using YamlDotNet.RepresentationModel;
using Map=System.Collections.Generic.Dictionary<string,object>;
using static Util;

// Only the required top-level blocks change. Unrelated YAML, including subscription data, stays in memory.
sealed class Profile {
    readonly string[] lines;
    readonly Dictionary<string,int> pos=new Dictionary<string,int>();
    readonly YamlMappingNode root;
    public readonly string Raw;
    public readonly string[] Rules;
    public readonly HashSet<string> Groups=new HashSet<string>(StringComparer.Ordinal);
    public readonly Dictionary<string,YamlMappingNode> Nodes=new Dictionary<string,YamlMappingNode>(StringComparer.Ordinal);
    public readonly int Port;
    public static YamlNode Val(YamlMappingNode map,string name){
        YamlNode n;return map!=null&&map.Children.TryGetValue(new YamlScalarNode(name),out n)?n:null;
    }
    public static string Field(YamlMappingNode map,string name){return (Val(map,name) as YamlScalarNode)?.Value??"";}
    public Profile(string raw){
        Raw=raw;
        lines=raw.Split('\n');
        try{
            var docs=new YamlStream();docs.Load(new StringReader(raw));
            Need(docs.Documents.Count==1,"不支持多文档订阅。");
            root=(YamlMappingNode)docs.Documents[0].RootNode;
            foreach(var item in root.Children){
                string key=((YamlScalarNode)item.Key).Value;
                int line=(int)item.Key.Start.Line-1;
                Need(line>=0&&line<lines.Length&&item.Key.Start.Column==1,"请使用 Clash Verge 生成的标准配置。");
                pos.Add(key,line);
            }
            var rules=(YamlSequenceNode)Val(root,"rules");
            Rules=rules.Children.Cast<YamlScalarNode>().Select(n=>n.Value).ToArray();
            Need(Rules.Length>0 && Rules.All(x=>!string.IsNullOrEmpty(x)&&!x.Contains(Tag)) && !Raw.Contains("SkyVoice22"),"检测到旧的临时配置，请先在 Clash 中重载订阅。");
            var groups=Val(root,"proxy-groups") as YamlSequenceNode;
            if(groups!=null)foreach(YamlMappingNode n in groups.Children)Groups.Add(Field(n,"name"));
            var proxies=Val(root,"proxies") as YamlSequenceNode;
            if(proxies!=null)foreach(YamlMappingNode n in proxies.Children)Nodes.Add(Field(n,"name"),n);
            int.TryParse(Field(root,"mixed-port"),out Port);
            Need(Port>0&&Port<65536&&!string.Equals(Field(root,"allow-lan"),"true",StringComparison.OrdinalIgnoreCase),"需要 Clash 本机混合端口，且未开启局域网共享。");
            var tun=Val(root,"tun") as YamlMappingNode;
            Need(!string.Equals(Field(tun,"enable"),"true",StringComparison.OrdinalIgnoreCase),"请先在 Clash 中关闭常规 TUN。");
            Need(Val(Val(root,"rule-providers") as YamlMappingNode,Tag)==null,"配置中已有同名规则集。");
        }catch(Hint){throw;}catch{throw new Hint("无法解析当前订阅，请等待 Clash 加载完成后重试。");}
    }
    string Render(Dictionary<string,string> edit){
        var sb=new StringBuilder();
        var ordered=pos.OrderBy(x=>x.Value).ToList();
        int at=0;
        for(int i=0;i<ordered.Count;i++){
            var pair=ordered[i];string replace;
            if(!edit.TryGetValue(pair.Key,out replace))continue;
            for(;at<pair.Value;at++)sb.AppendLine(lines[at]);
            sb.AppendLine(replace);
            at=i+1<ordered.Count?ordered[i+1].Value:lines.Length;
        }
        for(;at<lines.Length;at++)sb.AppendLine(lines[at]);
        foreach(var p in edit)if(!pos.ContainsKey(p.Key))sb.AppendLine(p.Value);
        return sb.ToString().Replace("\r\n","\n");
    }
    static string YamlSection(string n,YamlNode a){
        var m=new YamlMappingNode();m.Add(n,a);
        var w=new StringWriter();new YamlStream(new YamlDocument(m)).Save(w,false);
        string str=w.ToString().Replace("\r\n","\n").TrimEnd();
        if(str.EndsWith("\n..."))str=str.Substring(0,str.Length-4);
        return str;
    }
    public string Original(string mode){
        Need(new[]{"rule","global","direct"}.Contains(mode),"未知 Clash 模式。");
        return Render(new Dictionary<string,string>{{"mode","mode: "+mode}});
    }
    public const int Prefix=3;
    public string Compose(string target){
        Need(!string.IsNullOrWhiteSpace(target)&&target.IndexOfAny(new[]{',','\r','\n'})<0,"请选择名称中不含逗号的策略组或节点。");
        var t=new Map{{"device",Tag},{"enable",false},{"auto-route",true},{"auto-detect-interface",false},
            {"strict-route",false},{"stack","gvisor"},{"mtu",1500},{"dns-mode","disabled"},
            {"dns-hijack",Array.Empty<string>()},{"inet6-address",Array.Empty<string>()},{"route-address",Nets}};
        var first="AND,((IN-TYPE,TUN),(RULE-SET,"+Tag+",no-resolve),(OR,((AND,((NETWORK,UDP),(DST-PORT,3478))),(AND,((NETWORK,TCP),(DST-PORT,443),(PROCESS-NAME,Skydive.exe)))))),"+target;
        var http="AND,((PROCESS-NAME,Skydive.exe),(NETWORK,TCP),(DST-PORT,443),(NOT,((OR,((IP-CIDR,10.0.0.0/8,no-resolve),(IP-CIDR,127.0.0.0/8,no-resolve),(IP-CIDR,172.16.0.0/12,no-resolve),(IP-CIDR,192.168.0.0/16,no-resolve),(IP-CIDR,169.254.0.0/16,no-resolve),(IP-CIDR6,::1/128,no-resolve),(IP-CIDR6,fc00::/7,no-resolve),(IP-CIDR6,fe80::/10,no-resolve)))))),"+target;
        var sb=new StringBuilder("rules:\n");
        foreach(string rule in new[]{first,"IN-TYPE,TUN,REJECT",http}.Concat(Rules))sb.Append("- ").Append(J(rule)).Append('\n');
        var providers=new YamlMappingNode();
        var existing=Val(root,"rule-providers") as YamlMappingNode;
        if(existing!=null)foreach(var pair in existing.Children)providers.Add(pair.Key,pair.Value);
        var data=new YamlMappingNode();
        data.Add("type","inline");data.Add("behavior","ipcidr");
        data.Add("payload",new YamlSequenceNode(Nets.Select(v=>(YamlNode)new YamlScalarNode(v))));
        providers.Add(Tag,data);
        return Render(new Dictionary<string,string>{{"mode","mode: rule"},{"tun","tun: "+J(t)},{"rules",sb.ToString()},{"rule-providers",YamlSection("rule-providers",providers)}});
    }
    public void Matches(Map cfg,Map ps,Map[] old){
        Need(cfg.S("mode")=="rule","请将 Clash 切到规则模式。");
        Need(Port.ToString()==cfg.S("mixed-port")&&!cfg.B("allow-lan"),"Clash 端口与配置不同，请重载订阅。");
        Need(old.Length==Rules.Length&&old.All(r=>!r.D("extra").B("disabled")),"规则尚未同步，或存在手动停用的规则。");
        Need(Groups.All(k=>ps.ContainsKey(k))&&Nodes.Keys.All(k=>ps.ContainsKey(k)),"节点尚未同步，请等待 Clash 更新完毕。");
        for(int i=0;i<old.Length;i++){
            string expected=old[i].S("proxy");
            if(expected!="" && !Rules[i].Contains(expected))throw new Hint("磁盘规则与 Clash 运行状态不同，请重载当前订阅。");
        }
    }
    // Reuse only the chosen proxy and DNS entries. No controller, LAN port, TUN, or general proxy in the test instance.
    public string ProbeYaml(string leaf,int udp,int tcp,string dest){
        YamlMappingNode proxy;
        Need(Nodes.TryGetValue(leaf,out proxy),"该动态节点不能独立测速。请通过 Clash 查看延迟。");
        Need(Val(proxy,"dialer-proxy")==null,"暂不单独测试链式代理。");
        var clone=new YamlMappingNode();clone.Add("name","VoiceProbe");
        foreach(var item in proxy.Children)if(((YamlScalarNode)item.Key).Value!="name")clone.Add(item.Key,item.Value);
        var text=new StringBuilder("mode: rule\nallow-lan: false\nlog-level: error\nipv6: false\ntun:\n  enable: false\nprofile:\n  store-selected: false\n");
        text.AppendLine(YamlSection("proxies",new YamlSequenceNode(clone)));
        var dns=new YamlMappingNode();dns.Add("enable","true");dns.Add("use-hosts","true");dns.Add("ipv6","false");dns.Add("enhanced-mode","redir-host");
        foreach(string k in new[]{"default-nameserver","proxy-server-nameserver","nameserver"}){
            var x=Val(Val(root,"dns") as YamlMappingNode,k);
            if(x!=null)dns.Add(k,x);
        }
        text.AppendLine(YamlSection("dns",dns));
        string hostname=Field(proxy,"server");var h=Val(Val(root,"hosts") as YamlMappingNode,hostname);
        if(h!=null){var hh=new YamlMappingNode();hh.Add(hostname,h);text.AppendLine(YamlSection("hosts",hh));}
        text.AppendLine("tunnels:\n- udp,127.0.0.1:"+udp+","+dest+":3478,VoiceProbe\n- tcp,127.0.0.1:"+tcp+",chatgpt.com:443,VoiceProbe\nrules:\n- MATCH,REJECT");
        return text.ToString();
    }
}
sealed class CoreChild:IDisposable{
    public readonly string Dir=Path.Combine(Path.GetTempPath(),"SkydiveTray-"+Guid.NewGuid().ToString("N"));
    public Process Child;
    public CoreChild(){
        Directory.CreateDirectory(Dir);
        try{
            string src=Path.Combine(Root,"Country.mmdb");
            if(File.Exists(src))File.Copy(src,Path.Combine(Dir,"Country.mmdb"));
        }catch{Dispose();throw;}
    }
    public void Start(string data,bool check){
        var pi=new ProcessStartInfo(CorePath,(check?"-t ":"")+"-d \""+Dir+"\" -f -"){
            WorkingDirectory=Dir,CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
            RedirectStandardError=true,RedirectStandardOutput=true};
        pi.EnvironmentVariables.Clear();
        foreach(var k in new[]{"SystemRoot","SystemDrive","WINDIR","TEMP","TMP"})pi.EnvironmentVariables[k]=Environment.GetEnvironmentVariable(k);
        Child=new Process{StartInfo=pi};
        bool valid=false;
        Child.OutputDataReceived+=(o,e)=>{if(check&&e.Data!=null&&e.Data.Contains("test is successful"))valid=true;};
        Child.ErrorDataReceived+=(o,e)=>{};
        Child.Start();Child.BeginOutputReadLine();Child.BeginErrorReadLine();
        byte[] b=UTF.GetBytes(data);using(var pipe=Child.StandardInput.BaseStream)pipe.Write(b,0,b.Length);
        if(check){
            Need(Child.WaitForExit(14000),"Clash 配置检查超时。");
            Child.WaitForExit();Need(Child.ExitCode==0&&valid,"Clash 内核未通过配置检查，保留原配置。");
        }
    }
    public static void Validate(string text){using(var w=new CoreChild())w.Start(text,true);}
    public void Dispose(){
        try{if(Child!=null&&!Child.HasExited){Child.Kill();Child.WaitForExit(3000);}}catch{}
        if(Child!=null)Child.Dispose();
        try{Directory.Delete(Dir,true);}catch{}
    }
}
