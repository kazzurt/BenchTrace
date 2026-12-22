using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace BenchTrace {
    // What the project's repository says the newest version is.
    sealed class Release {
        public string Version="",Hash="",Notes="";
        // The program of a version is always fetched from that version's tag in the one repository.
        public string Url {get{return Updater.Home+"v"+Version+"/"+App.Name+".exe";}}
    }

    // Looks in the project's repository for a newer BenchTrace and replaces this program with it.
    // The window only looks and offers. Nothing is replaced until the person at the screen
    // selects it, and the offer waits while a recording is running.
    static class Updater {
        public const string Home="https://raw.githubusercontent.com/kazzurt/BenchTrace/";
        public const string ListUrl=Home+"main/latest.txt";
        const int Limit=32*1024*1024;
        // The tests answer in place of the network and name a stand-in for the program file.
        public static Func<string,byte[]> Fetch=Download;
        public static Func<string> Self=delegate{return Application.ExecutablePath;};

        // One request to the repository over HTTPS. A redirect is refused, so the answer can only
        // come from the address that was asked. No sign-in is offered to a proxy, and the whole
        // download has 45 seconds.
        static byte[] Download(string url) {
            if(!url.StartsWith(Home,StringComparison.Ordinal))throw new IOException("That address is not in the "+App.Name+" repository.");
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(url);
            request.UserAgent=App.Name+"/"+App.Version;
            request.AllowAutoRedirect=false;
            request.Timeout=12000;request.ReadWriteTimeout=12000;
            double until=Devices.Now+45;
            using(var response=(HttpWebResponse)request.GetResponse()) {
                if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("The repository answered "+(int)response.StatusCode+".");
                using(Stream s=response.GetResponseStream()) using(var all=new MemoryStream()) {
                    var buffer=new byte[65536];int n;
                    while((n=s.Read(buffer,0,buffer.Length))>0) {
                        all.Write(buffer,0,n);
                        if(all.Length>Limit)throw new IOException("The download is larger than expected.");
                        if(Devices.Now>until)throw new IOException("The download took too long.");
                    }
                    return all.ToArray();
                }
            }
        }
        static readonly Regex VersionForm=new Regex(@"\A[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}\z",RegexOptions.CultureInvariant);
        static readonly Regex HashForm=new Regex(@"\A[0-9A-Fa-f]{64}\z",RegexOptions.CultureInvariant);
        // latest.txt in the repository: version=3.2.0, sha256=the program's hash, notes=one line.
        public static Release Parse(string text) {
            var r=new Release();
            foreach(string raw in (text??"").Replace("\uFEFF","").Replace("\r","").Split('\n')) {
                int cut=raw.IndexOf('=');if(cut<1)continue;
                string k=raw.Substring(0,cut).Trim().ToLowerInvariant(),v=raw.Substring(cut+1).Trim();
                if(k=="version")r.Version=v;
                else if(k=="sha256")r.Hash=v.ToUpperInvariant();
                else if(k=="notes") {
                    var sb=new StringBuilder();
                    foreach(char ch in v)if(!Char.IsControl(ch)&&sb.Length<120)sb.Append(ch);
                    r.Notes=sb.ToString();
                }
            }
            if(!VersionForm.IsMatch(r.Version)||!HashForm.IsMatch(r.Hash))throw new FormatException("The list of versions could not be read.");
            return r;
        }
        // Below zero when a is the older of two versions written as 3.2.0.
        public static int Compare(string a,string b) {
            string[] x=a.Split('.'),y=b.Split('.');
            for(int i=0;i<3;i++) {
                int p=int.Parse(x[i],Format.Inv),q=int.Parse(y[i],Format.Inv);
                if(p!=q)return p<q?-1:1;
            }
            return 0;
        }
        public static Release Latest(){return Parse(Encoding.UTF8.GetString(Fetch(ListUrl)));}
        public static bool Newer(Release r){return r!=null&&Compare(r.Version,App.Version)>0;}
        public static string Sha256(byte[] data) {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
        }
        static void Remove(string file){try{if(File.Exists(file))File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}}
        // Writes a file all the way to the disk, or leaves none.
        public static void Write(string file,byte[] data) {
            try {
                using(var f=new FileStream(file,FileMode.Create,FileAccess.Write,FileShare.None)){f.Write(data,0,data.Length);f.Flush(true);}
            } catch {Remove(file);throw;}
        }
        // Downloads the new program beside the one in use. It is kept only if its hash is the one
        // in the list and Windows reads it as that version of BenchTrace.
        public static string Stage(Release r,string program) {
            byte[] data=Fetch(r.Url);
            if(Sha256(data)!=r.Hash)throw new IOException("The download does not match the published program, so it was not used.");
            string staged=program+".new";
            Write(staged,data);
            try {
                var info=FileVersionInfo.GetVersionInfo(staged);
                if(info.ProductName!=App.Name||!(info.FileVersion??"").StartsWith(r.Version+".",StringComparison.Ordinal))
                    throw new IOException("The download is not "+App.Name+" "+r.Version+".");
            } catch {Remove(staged);throw;}
            return staged;
        }
        // A download that will not be used after all.
        public static void Discard(string program){Remove(program+".new");}
        // Security software can hold a new file for a moment, so a rename is tried a few times.
        static void Move(string from,string to) {
            for(int i=0;;i++) {
                try{File.Move(from,to);return;}
                catch(IOException){if(i>=4)throw;} catch(UnauthorizedAccessException){if(i>=4)throw;}
                Thread.Sleep(150);
            }
        }
        // Windows does not let a running program be overwritten, but it can be renamed. The new
        // program takes its name. The old one keeps the name with .old added until the new one
        // has shown its window. If the new one cannot take the name, the old one gets it back.
        public static void Swap(string program,string staged) {
            string old=program+".old";
            if(File.Exists(old))File.Delete(old);
            Move(program,old);
            try{Move(staged,program);}
            catch {
                try{Move(old,program);}catch(IOException){}catch(UnauthorizedAccessException){}
                throw;
            }
        }
        // Puts the earlier program back under its name when the new one cannot be used.
        public static bool Restore(string program) {
            string old=program+".old",bad=program+".new";
            if(!File.Exists(old))return false;
            // Security software that stopped the new program may still be holding it, so both renames are tried a few times.
            try {
                if(File.Exists(program)){Remove(bad);Move(program,bad);}
                Move(old,program);
                return true;
            } catch(IOException){return false;} catch(UnauthorizedAccessException){return false;}
        }
        // Removes what an update left behind. True when nothing is left. If the program itself is
        // missing, one of the leftovers is the only copy, so it is given the name instead.
        public static bool CleanUp(string program) {
            if(!File.Exists(program)) {
                try {
                    if(File.Exists(program+".old"))File.Move(program+".old",program);
                    else if(File.Exists(program+".new"))File.Move(program+".new",program);
                } catch(IOException){} catch(UnauthorizedAccessException){}
                return false;
            }
            Remove(program+".old");Remove(program+".new");
            return !File.Exists(program+".old")&&!File.Exists(program+".new");
        }
        // Starts the program that has just been put in place and waits to see it come up. One
        // that Windows will not start, or that stops at once, is taken out again and the earlier
        // program is put back under its name. Returns what went wrong, or nothing.
        // The words a program is started with when it takes over from another copy: it waits for
        // that copy to let go of the instruments, and opens the run that was on screen.
        public static string Words(string open){return "--updated"+(String.IsNullOrEmpty(open)?"":" \""+open+"\"");}
        public static string HandOver(string program,string open,out bool restored) {
            string problem="";restored=false;
            try {
                using(Process p=Process.Start(program,Words(open))) {
                    bool up=false;
                    for(int i=0;i<100&&!up&&!p.HasExited;i++) {
                        try{up=p.WaitForInputIdle(200);}catch(InvalidOperationException){Thread.Sleep(200);}
                    }
                    if(!up&&p.HasExited)problem="It stopped as soon as it started.";
                }
            } catch(Exception e){problem=e.Message;}
            if(problem!="")restored=Restore(program);
            return problem;
        }
        // Looks once in the background when the program starts. A computer that cannot reach the
        // repository simply gets no offer.
        public static void Look(Session session) {
            var t=new Thread(new ThreadStart(delegate {
                try{Release r=Latest();if(Newer(r))session.Offer=r;}
                catch(Exception){}
            }));
            t.IsBackground=true;t.Name="BenchTrace update check";t.Start();
        }
        // "BenchTrace.exe --update" replaces the program without opening a window, for an
        // administrator's script. 0: the newest version is in place. 1: it could not be done.
        public static int Quiet() {
            string program=Self();
            try {
                Release r=Latest();
                if(!Newer(r))return 0;
                Swap(program,Stage(r,program));
                return 0;
            } catch(Exception e){Faults.Log(e,"update");return 1;}
        }
    }
}
