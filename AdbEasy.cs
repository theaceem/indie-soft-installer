using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

internal partial class Installer {
    sealed partial class Wizard {
        const string PlatformToolsPage="https://developer.android.com/tools/releases/platform-tools";
        static string CacheRoot { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Indie Soft Installer","platform-tools-cache"); } }
        static readonly string[] RequiredAdbFiles={"adb.exe","AdbWinApi.dll","AdbWinUsbApi.dll"};
        static bool CompleteTools(string root) { return !String.IsNullOrEmpty(root)&&RequiredAdbFiles.All(n=>File.Exists(Path.Combine(root,n))); }
        void LocateAdb(){
            if(File.Exists(tools.adb))return;
            var roots=new List<string>();
            roots.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"platform-tools"));
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Android","Sdk","platform-tools"));
            foreach(string env in new[]{"ANDROID_HOME","ANDROID_SDK_ROOT"}){
                string value=Environment.GetEnvironmentVariable(env);
                if(!String.IsNullOrWhiteSpace(value))roots.Add(Path.Combine(value,"platform-tools"));
            }
            if(Directory.Exists(CacheRoot))roots.AddRange(Directory.GetDirectories(CacheRoot).OrderByDescending(x=>Directory.GetLastWriteTimeUtc(x)));
            foreach(string d in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')){
                if(!String.IsNullOrWhiteSpace(d)&&Path.IsPathRooted(d.Trim('"')))roots.Add(d.Trim('"'));
            }
            foreach(string dir in roots)if(CompleteTools(dir)){tools.adb=Path.Combine(dir,"adb.exe");return;}
        }
        static void ExtractAdb(string source,string destination){
            Directory.CreateDirectory(destination);
            using(var zip=ZipFile.OpenRead(source)){
                foreach(string file in RequiredAdbFiles){
                    var matches=zip.Entries.Where(x=>String.Equals(x.FullName.Replace('\\','/'),"platform-tools/"+file,StringComparison.OrdinalIgnoreCase)).ToArray();
                    if(matches.Length!=1||matches[0].Length<=0||matches[0].Length>64L*1024*1024)throw new InvalidDataException("Неверный архив Android Platform Tools.");
                    using(var input=matches[0].Open())using(var output=new FileStream(Path.Combine(destination,file),FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        byte[] buffer=new byte[32768];long count=0;int n;
                        while((n=input.Read(buffer,0,buffer.Length))>0){count+=n;if(count>64L*1024*1024)throw new InvalidDataException("Слишком большой файл.");output.Write(buffer,0,n);}
                        if(count!=matches[0].Length)throw new InvalidDataException("Повреждённый архив.");
                    }
                }
            }
        }
        static bool LocalAddress(string value,out string target){
            target=null;
            string[] parts=value.Trim().Split(':');
            if(parts.Length<1||parts.Length>2||!Regex.IsMatch(parts[0],@"^\d{1,3}(\.\d{1,3}){3}$"))return false;
            IPAddress ip;if(!IPAddress.TryParse(parts[0],out ip))return false;
            var b=ip.GetAddressBytes();if(b.Length!=4||!(b[0]==10||(b[0]==192&&b[1]==168)||(b[0]==172&&b[1]>=16&&b[1]<=31)||(b[0]==169&&b[1]==254)))return false;
            int port=5555;if(parts.Length==2&&(!Int32.TryParse(parts[1],out port)||port<1||port>65535))return false;
            target=ip.ToString()+":"+port;return true;
        }
        static bool EasyTest(){
            string x;
            return LocalAddress("192.168.1.15",out x)&&x=="192.168.1.15:5555"&&LocalAddress("10.0.0.3:37121",out x)&&x=="10.0.0.3:37121"&&!LocalAddress("8.8.8.8",out x)&&!LocalAddress("192.168.1.1;whoami",out x)&&!LocalAddress("192.168.1.1:99999",out x)&&!LocalAddress("127.0.0.1",out x);
        }
        string AdbDialog(){
            LocateAdb();
            var dialog=new Window{Title="Подключение Android TV",Owner=window,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=520,Height=440,ResizeMode=ResizeMode.NoResize};
            var panel=new StackPanel{Margin=new Thickness(25)};
            dialog.Content=panel;
            panel.Children.Add(new TextBlock{Text="Подключение приставки",FontSize=24,FontWeight=FontWeights.SemiBold});
            var status=new TextBlock{Text=File.Exists(tools.adb)?"ADB найден.":"ADB не найден. Загрузите официальные Platform Tools.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,10)};
            panel.Children.Add(status);
            var open=new Button{Content="Открыть официальную загрузку Google",Height=34,Margin=new Thickness(0,0,0,8)};
            open.Click+=(s,e)=>{try{Process.Start(new ProcessStartInfo(PlatformToolsPage){UseShellExecute=true});}catch{status.Text="Не удалось открыть браузер.";}};
            panel.Children.Add(open);
            var pick=new Button{Content="Выбрать скачанный ZIP или adb.exe",Height=34};
            pick.Click+=(s,e)=>{
                var dlg=new Microsoft.Win32.OpenFileDialog{Filter="Android Platform Tools|*.zip;adb.exe",CheckFileExists=true};
                if(dlg.ShowDialog(dialog)!=true)return;
                try{
                    if(Path.GetExtension(dlg.FileName).Equals(".zip",StringComparison.OrdinalIgnoreCase)){
                        string dest=Path.Combine(CacheRoot,Guid.NewGuid().ToString("N"));
                        ExtractAdb(dlg.FileName,dest);tools.adb=Path.Combine(dest,"adb.exe");
                    }else if(Path.GetFileName(dlg.FileName).Equals("adb.exe",StringComparison.OrdinalIgnoreCase))tools.adb=dlg.FileName;
                    else throw new InvalidDataException();
                    status.Text="ADB готов.";
                }catch{status.Text="Не удалось открыть Platform Tools. Скачайте ZIP с официального сайта Google.";}
            };
            panel.Children.Add(pick);
            panel.Children.Add(new TextBlock{Text="На телевизоре включите отладку по сети и подтвердите подключение. Введите IP своей приставки (при необходимости с портом).",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,18,0,8)});
            var input=new TextBox{Height=35,FontSize=17,ToolTip="192.168.1.15:5555"};
            panel.Children.Add(input);
            var connect=new Button{Content="Подключить по IP",Height=34,Margin=new Thickness(0,8,0,8)};
            string target=null;
            connect.Click+=(s,e)=>{
                string address;
                if(!File.Exists(tools.adb)){status.Text="Сначала выберите Platform Tools.";return;}
                if(!LocalAddress(input.Text,out address)){status.Text="Введите корректный IP устройства в своей локальной сети.";return;}
                target=address;dialog.DialogResult=true;
            };
            panel.Children.Add(connect);
            var search=new Button{Content="Найти уже подключённые устройства",Height=34};
            search.Click+=(s,e)=>dialog.DialogResult=true;panel.Children.Add(search);
            dialog.ShowDialog();return target;
        }
    }
}
