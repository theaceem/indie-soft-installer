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
using System.Windows.Media;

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
        static Brush Paint(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
        TextBlock ConnectionText(string title,int size,string color){return new TextBlock{Text=title,FontSize=size,Foreground=Paint(color),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};}
        Button ConnectionButton(string title,bool primary=false){return new Button{Content=title,FontSize=15,FontWeight=FontWeights.SemiBold,Padding=new Thickness(15,9,15,9),Margin=new Thickness(0,5,0,5),Background=Paint(primary?"#FFBF88":"#203C4B"),Foreground=Paint(primary?"#132432":"#E6F0F6"),BorderThickness=new Thickness(0),Cursor=System.Windows.Input.Cursors.Hand};}
        Window ConnectionWindow(out Func<string> result){
            LocateAdb();
            var dialog=new Window{Title="Indie Soft  /  Подключение",WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=620,SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height-20,ResizeMode=ResizeMode.NoResize,Background=Paint("#0B202D"),Foreground=Paint("#F6FAFF"),FontFamily=new FontFamily("Segoe UI")};
            if(window.IsLoaded)dialog.Owner=window;
            ApplyBrandIcon(dialog);
            var panel=new StackPanel{Margin=new Thickness(30,24,30,24)};
            dialog.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            panel.Children.Add(ConnectionText("INDIE SOFT  /  НАСТРОЙКА",13,"#FFBF88"));
            panel.Children.Add(new TextBlock{Text="Подключите приставку",FontSize=32,FontWeight=FontWeights.SemiBold,Foreground=Paint("#F6FAFF"),Margin=new Thickness(0,0,0,10)});
            panel.Children.Add(ConnectionText("Компьютер и телевизор должны быть в одной домашней сети.",16,"#C5D6E1"));
            var instructions=new StackPanel{Margin=new Thickness(14)};
            instructions.Children.Add(ConnectionText("01   Где найти IP-адрес",17,"#FFBF88"));
            instructions.Children.Add(ConnectionText("На ТВ: Настройки → Сеть и Интернет → ваша сеть Wi-Fi → IP-адрес. Например, 192.168.1.15.",15,"#E6F0F6"));
            instructions.Children.Add(ConnectionText("02   Разрешите подключение",17,"#FFBF88"));
            instructions.Children.Add(ConnectionText("Настройки → Система / Об устройстве → нажмите «Сборка» 7 раз. Затем в параметрах разработчика включите отладку по сети и подтвердите запрос на ТВ.",15,"#E6F0F6"));
            panel.Children.Add(new Border{Background=Paint("#122E3D"),CornerRadius=new CornerRadius(14),Child=instructions,Margin=new Thickness(0,4,0,15)});
            panel.Children.Add(ConnectionText("IP-адрес приставки",14,"#C5D6E1"));
            var input=new TextBox{Height=46,Padding=new Thickness(12,9,12,9),FontSize=19,Background=Paint("#102C3B"),Foreground=Brushes.White,CaretBrush=Brushes.White,BorderBrush=Paint("#A77A58"),ToolTip="Например: 192.168.1.15"};
            panel.Children.Add(input);
            panel.Children.Add(ConnectionText("Порт 5555 подставляется автоматически. Если ТВ показывает другой порт, можно ввести IP:порт.",13,"#A8C1D0"));
            var status=ConnectionText("",14,"#FFCB9A");
            var toolsPanel=new StackPanel{Margin=new Thickness(0,8,0,8)};
            var setup=ConnectionText("Нужен компонент подключения Windows. Это делается один раз.",14,"#FFCB9A");toolsPanel.Children.Add(setup);
            var open=ConnectionButton("Скачать официальный компонент Google  ↗");
            open.Click+=(sender,e)=>{try{Process.Start(new ProcessStartInfo(PlatformToolsPage){UseShellExecute=true});}catch{status.Text="Не удалось открыть браузер.";}};
            toolsPanel.Children.Add(open);
            var pick=ConnectionButton("Выбрать скачанный ZIP или adb.exe");
            pick.Click+=(sender,e)=>{
                var dlg=new Microsoft.Win32.OpenFileDialog{Filter="Android Platform Tools|*.zip;adb.exe",CheckFileExists=true};
                if(dlg.ShowDialog(dialog)!=true)return;
                try{
                    if(Path.GetExtension(dlg.FileName).Equals(".zip",StringComparison.OrdinalIgnoreCase)){
                        string dest=Path.Combine(CacheRoot,Guid.NewGuid().ToString("N"));
                        ExtractAdb(dlg.FileName,dest);tools.adb=Path.Combine(dest,"adb.exe");
                    }else if(Path.GetFileName(dlg.FileName).Equals("adb.exe",StringComparison.OrdinalIgnoreCase))tools.adb=dlg.FileName;
                    else throw new InvalidDataException();
                    toolsPanel.Visibility=Visibility.Collapsed;status.Text="Компонент готов.";input.Focus();
                }catch{status.Text="Не удалось открыть компонент. Используйте официальный ZIP Google.";}
            };
            toolsPanel.Children.Add(pick);toolsPanel.Visibility=File.Exists(tools.adb)?Visibility.Collapsed:Visibility.Visible;panel.Children.Add(toolsPanel);
            panel.Children.Add(status);
            string target=null;
            var connect=ConnectionButton("Подключить приставку  →",true);connect.IsDefault=true;
            connect.Click+=(sender,e)=>{
                string address;
                if(!File.Exists(tools.adb)){status.Text="Сначала установите компонент подключения.";return;}
                if(!LocalAddress(input.Text,out address)){status.Text="Введите локальный IP-адрес, например 192.168.1.15.";return;}
                target=address;dialog.DialogResult=true;
            };
            panel.Children.Add(connect);
            var search=ConnectionButton("Устройство уже подключено");search.Click+=(sender,e)=>dialog.DialogResult=true;panel.Children.Add(search);
            dialog.Loaded+=(sender,e)=>input.Focus();result=()=>target;return dialog;
        }
        string AdbDialog(){Func<string> target;var dialog=ConnectionWindow(out target);dialog.ShowDialog();return target();}
    }
}