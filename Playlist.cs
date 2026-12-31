using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal partial class Installer {
    static bool PlaylistUrl(string link){
        Uri u;
        return link.Length<=4096 && !Regex.IsMatch(link,@"[\s\\]") &&
            Uri.TryCreate(link,UriKind.Absolute,out u) && u.Scheme=="https" &&
            !u.IsLoopback && u.HostNameType==UriHostNameType.Dns && u.Host.Contains(".") &&
            u.UserInfo=="" && u.Fragment=="" && u.AbsolutePath!="/";
    }
    int SendPlaylist(string id,string link){
        if(!Serial(id)||!PlaylistUrl(link)||!File.Exists(adb))throw new InvalidOperationException();
        string job=Guid.NewGuid().ToString("N"),prefix="-s "+id+" ";
        string args=prefix+"shell -T content write --uri content://studio.indiesoft.tv.activation/playlist/"+job;
        var cfg=new ProcessStartInfo(adb,args){UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        using(var proc=Process.Start(cfg)){
            proc.BeginOutputReadLine();proc.BeginErrorReadLine();
            byte[] data=Encoding.UTF8.GetBytes(link+"\n");
            try{
                var writer=proc.StandardInput.BaseStream;
                if(!writer.WriteAsync(data,0,data.Length).Wait(6000)){proc.Kill();throw new TimeoutException();}
                proc.StandardInput.Close();
                if(!proc.WaitForExit(15000)){proc.Kill();throw new TimeoutException();}
                if(proc.ExitCode!=0)throw new IOException();
            }finally{Array.Clear(data,0,data.Length);}
        }
        for(int n=0;n<45;n++){
            string response=Run(prefix+Provider+"playlistStatus --arg "+job);
            var m=Regex.Match(response,@"\bchannels=(-?\d+)\b");
            if(!m.Success)throw new InvalidOperationException("Проверьте, что Indie TV установлен и активирован на этой приставке.");
            int count=Int32.Parse(m.Groups[1].Value);
            if(count>0)return count;
            if(count<0)throw new InvalidOperationException("Приставка не смогла прочитать плейлист. Проверьте ссылку и подключение к интернету.");
            Thread.Sleep(1000);
        }
        throw new TimeoutException();
    }
    sealed partial class Wizard {
        bool onlyTv;
        PasswordBox link;
        Button provider,tv;
        void SetupTv(){
            tv=Get<Button>("Tv");link=Get<PasswordBox>("Link");provider=Get<Button>("Provider");
            tv.Click+=async(s,e)=>{onlyTv=true;Render(1);await Scan(false);};
            provider.Click+=(s,e)=>{
                if(demo){Text("Error","В полной версии откроется сайт провайдера в браузере.");return;}
                try{Process.Start(new ProcessStartInfo("https://ilook.tv/"){UseShellExecute=true});}
                catch{Text("Error","Откройте кабинет провайдера в браузере самостоятельно.");}
            };
        }
        void ChannelPage(){
            page=5;
            Show("Devices",false);Show("Field",false);Show("Progress",false);Show("Tv",false);
            Show("Back",onlyTv);Show("Next",true);Show("More",true);Show("Playlist",true);
            Text("Title","Подключить ТВ");Text("Accent","через iLook");
            Text("Info",demo?"В демо используется пример. Покупки и подключения не будет.":"Выберите и оплатите подписку на сайте провайдера. Затем вставьте ссылку из личного кабинета.");
            Text("Error",!onlyTv&&!demo&&!homeVerified?"Кнопка «Домой» не назначена. Штатный лаунчер сохранён.":"");Text("Step","По желанию");
            Get<StackPanel>("Dots").Children.Clear();
            if(demo)link.Password="https://example.org/demo.m3u";
            next.Content="Подключить    →";more.Content=onlyTv?"Отмена":"Пропустить";
            link.Focus();
        }
        async Task ConnectTv(){
            string input=link.Password.Trim();
            if(!PlaylistUrl(input)){Text("Error","Вставьте полную HTTPS-ссылку на плейлист M3U.");return;}
            string id=(string)devices.SelectedItem;
            if(!demo&&MessageBox.Show(window,"Приставка: "+id+"\nДобавить плейлист? Если список уже есть, он будет заменён после проверки нового.", "Indie TV",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            Lock(true);Text("Error","Проверяем плейлист…");
            try{
                int count;
                if(demo){await Task.Delay(750);count=0;}
                else count=await Task.Run(()=>tools.SendPlaylist(id,input));
                link.Clear();Render(4);
                if(!demo)Text("Info","Плейлист сохранён. Каналов в списке: "+count+". Откройте Indie TV на приставке.");
            }catch(InvalidOperationException e){Text("Error",e.Message);}
            catch{Text("Error","Нет подтверждения от приставки. Проверьте подключение и повторите попытку.");}
            finally{Lock(false);}
        }
    }
}

