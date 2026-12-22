using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BenchTrace {
    // Per-user installation: no administrator rights, nothing outside the user's profile.
    // There is no separate setup program. BenchTrace.exe placed in the program folder registers
    // itself when it starts, a copy run from anywhere else can install itself, and
    // "BenchTrace.exe --uninstall" removes it again. Recordings and settings are never touched.
    static class Installer {
        public const string UninstallKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\BenchTrace";
        public static string Folder {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs",App.Name);}}
        public static string Program {get{return Path.Combine(Folder,App.Name+".exe");}}
        public static string MenuLink {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),App.Name+".lnk");}}
        public static string DesktopLink {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),App.Name+".lnk");}}

        // The program's icon as a picture of at least the given size. The larger frames of the
        // icon file are PNG, which Icon.ToBitmap cannot read, so the frame is decoded directly.
        public static System.Drawing.Image Picture(int size) {
            try {
                using(Stream s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Wave.ico")) {
                    if(s==null)return null;
                    var data=new byte[s.Length];int read=0;
                    while(read<data.Length){int n=s.Read(data,read,data.Length-read);if(n<=0)break;read+=n;}
                    int count=BitConverter.ToUInt16(data,4),best=-1,width=0;
                    for(int i=0;i<count;i++) {
                        int w=data[6+16*i]==0?256:data[6+16*i];
                        if(best<0||(width<size&&w>width)||(w>=size&&w<width)){best=i;width=w;}
                    }
                    if(best<0)return null;
                    int at=6+16*best,length=BitConverter.ToInt32(data,at+8),offset=BitConverter.ToInt32(data,at+12);
                    if(data[offset]==0x89)return System.Drawing.Image.FromStream(new MemoryStream(data,offset,length));
                    using(var icon=new System.Drawing.Icon(new MemoryStream(data),width,width))return icon.ToBitmap();
                }
            } catch(Exception){return null;}
        }
        static void Shortcut(string link,string target,string description) {
            Type type=Type.GetTypeFromProgID("WScript.Shell");
            if(type==null)throw new InvalidOperationException("Windows Script Host is not available, so shortcuts cannot be created.");
            object shell=Activator.CreateInstance(type);
            object item=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{link});
            Type t=item.GetType();
            t.InvokeMember("TargetPath",BindingFlags.SetProperty,null,item,new object[]{target});
            t.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,item,new object[]{Path.GetDirectoryName(target)});
            t.InvokeMember("Description",BindingFlags.SetProperty,null,item,new object[]{description});
            t.InvokeMember("Save",BindingFlags.InvokeMethod,null,item,null);
        }
        public static bool Running() {
            foreach(var p in Process.GetProcessesByName(App.Name)) {
                try{if(String.Equals(p.MainModule.FileName,Program,StringComparison.OrdinalIgnoreCase))return true;}catch(Exception){}
            }
            return false;
        }
        static bool Installed(string path){return String.Equals(path,Program,StringComparison.OrdinalIgnoreCase);}
        // The copy in the program folder keeps its own registration in order each time it starts:
        // the Start menu shortcut, the entry in Windows' list of installed apps and, the first
        // time only, a desktop shortcut. That makes a program file placed in the folder an
        // installed one, and brings the version in the list up to date after an update.
        public static void Register(string self) {
            if(!Installed(self))return;
            bool first;string listed="";
            using(RegistryKey key=Registry.CurrentUser.OpenSubKey(UninstallKey)){first=key==null;if(key!=null)listed=key.GetValue("DisplayVersion") as string??"";}
            // The entry in Windows' list comes first: a shortcut that cannot be made must not keep the program off it.
            if(first||listed!=App.Version)using(RegistryKey key=Registry.CurrentUser.CreateSubKey(UninstallKey)) {
                key.SetValue("DisplayName",App.Name);
                key.SetValue("DisplayVersion",App.Version);
                key.SetValue("InstallLocation",Folder);
                key.SetValue("DisplayIcon",Program);
                key.SetValue("UninstallString","\""+Program+"\" --uninstall");
                key.SetValue("NoModify",1,RegistryValueKind.DWord);
                key.SetValue("NoRepair",1,RegistryValueKind.DWord);
                key.SetValue("EstimatedSize",(int)Math.Max(1,new FileInfo(Program).Length/1024),RegistryValueKind.DWord);
            }
            if(!File.Exists(MenuLink))TryShortcut(MenuLink);
            if(first&&!File.Exists(DesktopLink))TryShortcut(DesktopLink);
        }
        static void TryShortcut(string link) {
            try{Shortcut(link,Program,"Mark-10 force and travel recorder");}
            catch(Exception e){Faults.Log(e,"shortcut");}
        }
        // What a copy that is not the installed one has to offer, and the label for doing it.
        // Empty when there is nothing to offer. A Recordings folder beside the program marks a
        // copy that is meant to run where it is.
        public static string Offer(string self,out string action) {
            action="";
            if(Installed(self)||Directory.Exists(Path.Combine(Path.GetDirectoryName(self),"Recordings")))return "";
            if(!File.Exists(Program)){action="Install it";return App.Name+" is not installed for this Windows account.";}
            string have="";
            try {
                string[] parts=(FileVersionInfo.GetVersionInfo(Program).FileVersion??"").Split('.');
                if(parts.Length>=3)have=parts[0]+"."+parts[1]+"."+parts[2];
                if(have==""||Updater.Compare(have,App.Version)>=0)return "";
            } catch(Exception){return "";}
            action="Update the installed copy";
            return "The installed "+App.Name+" is "+have+" and this copy is "+App.Version+".";
        }
        // Puts this program into the program folder. It registers itself when it starts there.
        // The bytes are written to a new file and then given the name, so an installed copy is
        // never left half written, and the mark Windows puts on a downloaded file is not carried over.
        public static void InstallSelf(string self) {
            if(Installed(self))return;
            if(Running())throw new InvalidOperationException("The installed "+App.Name+" is running. Close it and try again.");
            Directory.CreateDirectory(Folder);
            string staged=Program+".new";
            Updater.Write(staged,File.ReadAllBytes(self));
            if(File.Exists(Program))Updater.Swap(Program,staged);else File.Move(staged,Program);
        }
        // "BenchTrace.exe --install" does the same without a window, for an administrator's script.
        public static int Quiet(string self) {
            try{InstallSelf(self);Register(Program);return 0;}
            catch(Exception e){Faults.Log(e,"install");return 1;}
        }
        // quiet removes it without asking or reporting, for an administrator's script.
        public static int Uninstall(bool quiet=false) {
            Application.EnableVisualStyles();
            if(!quiet&&MessageBox.Show("Remove "+App.Name+" from this computer?\n\nYour recordings and settings are kept.",App.Name,
                MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return 2;
            try {
                foreach(string link in new[]{MenuLink,DesktopLink})if(File.Exists(link))File.Delete(link);
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKey,false);
                if(!quiet)MessageBox.Show(App.Name+" was removed.",App.Name,MessageBoxButtons.OK,MessageBoxIcon.Information);
                // The running program cannot delete itself. After this process has ended, Windows
                // deletes the program file and then the folder, but only if nothing else is in it.
                string self=Application.ExecutablePath;
                if(String.Equals(Path.GetDirectoryName(self).TrimEnd('\\'),Folder.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)) {
                    var info=new ProcessStartInfo("cmd.exe","/c ping -n 4 127.0.0.1 >nul & del /f /q \""+self+"\" \""+self+".old\" \""+self+".new\" & rmdir \""+Folder+"\"");
                    info.CreateNoWindow=true;info.UseShellExecute=false;info.WorkingDirectory=Path.GetTempPath();
                    Process.Start(info);
                }
                return 0;
            } catch(Exception e) {
                if(!quiet)MessageBox.Show(App.Name+" could not be removed completely.\n\n"+e.Message,App.Name,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return 1;
            }
        }
    }
}
