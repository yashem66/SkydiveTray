using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Threading;
using System.Diagnostics;
using System.Security.Cryptography;
using static Util;
sealed class Quality {
    public string Name,Time,Delay="—",Jitter="—",Ratio="—";
    public bool TlsOk;
}
static class Probe {
    static int Port(Socket sock){
        sock.ExclusiveAddressUse=true;sock.Bind(new IPEndPoint(IPAddress.Loopback,0));
        return ((IPEndPoint)sock.LocalEndPoint).Port;
    }
    static double? Ping(UdpClient client,int ms){
        byte[] q={0,1,0,0,33,18,164,66,0,0,0,0,0,0,0,0,0,0,0,0};
        using(var rng=RandomNumberGenerator.Create())rng.GetBytes(q,8,12);
        var w=Stopwatch.StartNew();
        try{
            client.Send(q,q.Length);
            while(w.ElapsedMilliseconds<ms){
                client.Client.ReceiveTimeout=(int)Math.Max(10,ms-w.ElapsedMilliseconds);
                var peer=new IPEndPoint(IPAddress.Loopback,0);
                var a=client.Receive(ref peer);
                if(a.Length>=20&&a[0]==1&&a[1]==1&&a[2]*256+a[3]+20==a.Length&&q.Skip(4).SequenceEqual(a.Skip(4).Take(16)))return w.Elapsed.TotalMilliseconds;
            }
        }catch(SocketException){}
        return null;
    }
    public static Quality Run(string leaf,CancellationToken cancel){
        var doc=new Profile(CurrentFile());
        var dest=Dns.GetHostAddresses("stun.cloudflare.com").FirstOrDefault(v=>v.AddressFamily==AddressFamily.InterNetwork);
        Need(dest!=null,"无法解析公开 STUN 目标。");
        var ip=dest.GetAddressBytes();
        Need(ip[0]!=0&&ip[0]!=10&&ip[0]!=127&&ip[0]<224&&!(ip[0]==169&&ip[1]==254)&&!(ip[0]==172&&ip[1]>=16&&ip[1]<32)&&!(ip[0]==192&&ip[1]==168)&&!(ip[0]==100&&ip[1]>=64&&ip[1]<128)&&!(ip[0]==198&&(ip[1]==18||ip[1]==19)),"测速目标未解析到公网。");
        int u,t;string data;
        using(var a=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp))
        using(var b=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp)){
            u=Port(a);t=Port(b);data=doc.ProbeYaml(leaf,u,t,dest.ToString());CoreChild.Validate(data);
        }
        var result=new Quality{Name=leaf};
        using(var proc=new CoreChild()){
            cancel.ThrowIfCancellationRequested();
            proc.Start(data,false);
            try{
                using(cancel.Register(()=>{try{if(!proc.Child.HasExited)proc.Child.Kill();}catch{}})){
                    Thread.Sleep(850);Need(!proc.Child.HasExited,"测速进程未能启动。");
                    using(var client=new UdpClient(AddressFamily.InterNetwork)){
                        client.Connect(IPAddress.Loopback,u);
                        Ping(client,3300);
                        try{
                            using(var sock=new TcpClient()){sock.Connect(IPAddress.Loopback,t);sock.ReceiveTimeout=4500;sock.SendTimeout=4000;
                                using(var tls=new SslStream(sock.GetStream())){tls.AuthenticateAsClient("chatgpt.com",null,System.Security.Authentication.SslProtocols.None,false);result.TlsOk=tls.IsAuthenticated;}}
                        }catch{}
                        var v=new List<double>();var j=new List<double>();double? last=null;
                        for(int i=0;i<10;i++){
                            cancel.ThrowIfCancellationRequested();
                            Need(!proc.Child.HasExited,"测速进程已停止。");
                            var one=Ping(client,1700);
                            if(one.HasValue){v.Add(one.Value);if(last.HasValue)j.Add(Math.Abs(one.Value-last.Value));}
                            last=one;Thread.Sleep(150);
                        }
                        v.Sort();result.Ratio=v.Count+"/10";result.Time=DateTime.Now.ToString("HH:mm");
                        if(v.Count>0)result.Delay=((v[(v.Count-1)/2]+v[v.Count/2])/2).ToString("0");
                        if(j.Count>0)result.Jitter=j.Average().ToString("0.0");
                    }
                }
            }finally{data=null;}
        }
        return result;
    }
}
