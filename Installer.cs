using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Linq;

internal partial class Installer : Form {
    const string Provider = "shell content call --uri content://studio.indiesoft.tv.activation --method ";
    readonly Color ink=Color.FromArgb(8,25,37), gold=Color.FromArgb(255,191,139);
    ComboBox devices=new ComboBox();
    TextBox file=new TextBox(), hash=new TextBox(), request=new TextBox(), license=new TextBox();
    Label status=new Label();
    Panel body=new Panel();
    string adb;
    static bool Valid(string input,string rule){return Regex.IsMatch(input,"\\A"+rule+"\\z");}
    static bool Serial(string x){return Valid(x,"[A-Za-z0-9][A-Za-z0-9.:_-]{0,127}");}
    static bool Token(string x){return Valid(x,@"IS1\.[A-Za-z0-9_-]{80,110}");}
    static string Digest(string path){
        using(var s=File.OpenRead(path))using(var h=SHA256.Create())
            return BitConverter.ToString(h.ComputeHash(s)).Replace("-","");
    }
    static string Parse(string output){
        var m=Regex.Match(output,@"\brequest=(IST1\.[a-f0-9]{64})\b");
        if(!m.Success)throw new Exception("Нет кода привязки. Проверьте версию Indie Soft.");
        return m.Groups[1].Value;
    }
    string Run(string args){
        if(!File.Exists(adb))throw new Exception("Выберите adb.exe из Android SDK Platform Tools.");
        var psi=new ProcessStartInfo(adb,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        using(var p=Process.Start(psi)){
            var output=p.StandardOutput.ReadToEndAsync();p.BeginErrorReadLine();
            if(!p.WaitForExit(90000)){p.Kill();throw new Exception("Время ожидания истекло. Проверьте подключение.");}
            if(p.ExitCode!=0)throw new Exception("Ошибка ADB. Проверьте соединение и разрешение на экране ТВ.");
            return output.Result.Trim();
        }
    }
    async void Work(Func<string> job,Action<string> done){
        body.Enabled=false;status.Text="Подождите…";
        try{string result=await Task.Run(job);done(result);}
        catch(Exception ex){status.Text=ex.Message;}
        finally{body.Enabled=true;}
    }
    void Scan(){
        request.Clear();devices.Items.Clear();
        Work(()=>Run("devices"),s=>{
            foreach(var l in s.Split('\n')){
                var a=Regex.Split(l.Trim(),@"\s+");
                if(a.Length==2&&a[1]=="device"&&Serial(a[0]))devices.Items.Add(a[0]);
            }
            if(devices.Items.Count==1)devices.SelectedIndex=0;
            status.Text=devices.Items.Count==0?"Нет устройств. Подключите приставку по ADB и разрешите доступ.":"Выберите приставку. Проверьте её идентификатор перед установкой.";
        });
    }
    void Apply(bool install,bool activate){
        string id=devices.Text,path=file.Text,sum=hash.Text.Trim(),key=license.Text.Trim();
        if(!Serial(id)){status.Text="Сначала выберите приставку.";return;}
        if(install&&(!File.Exists(path)||!Valid(sum,"[a-fA-F0-9]{64}"))){status.Text="Выберите APK и вставьте SHA-256 от мастера.";return;}
        if(activate&&!Token(key)){status.Text="Вставьте ответ мастера для этой приставки.";return;}
        if(install&&MessageBox.Show("Установить "+Path.GetFileName(path)+" на "+id+"?",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        request.Clear();
        Work(()=>{
            if(install&&!String.Equals(Digest(path),sum,StringComparison.OrdinalIgnoreCase))throw new Exception("SHA-256 не совпадает. Установка отменена.");
            string prefix="-s "+id+" ";
            if(Run(prefix+"shell getprop ro.build.version.sdk")!="34"||!Run(prefix+"shell pm list features").Contains("feature:android.software.leanback"))
                throw new Exception("Для этой сборки нужна приставка с Android TV 14.");
            if(install&&!Regex.IsMatch(Run(prefix+"install -r \""+path+"\""),@"(?m)^Success\s*$"))throw new Exception("Установка не подтверждена.");
            if(!activate)return Parse(Run(prefix+Provider+"request"));
            if(!Run(prefix+Provider+"activate --arg "+key).Contains("activated=true"))throw new Exception("Лицензия отклонена. Проверьте код приставки.");
            return "";
        },s=>{request.Text=s;status.Text=activate?"Готово. Откройте Indie Soft на приставке.":"Передайте код привязки мастеру вместе с номером заказа.";});
    }
    void Place(Control c,int x,int y,int w,int h){c.SetBounds(x,y,w,h);body.Controls.Add(c);}
    void Caption(string s,int y){Place(new Label{Text=s,ForeColor=gold},30,y,630,26);}
    void Btn(string title,int x,int y,int width,Action click){
        var b=new Button{Text=title,FlatStyle=FlatStyle.Flat,BackColor=gold,ForeColor=ink};
        b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>click();Place(b,x,y,width,36);
    }
    void Pick(bool tools){
        using(var d=new OpenFileDialog{Filter=tools?"Android Platform Tools|adb.exe":"Android APK|*.apk"}){
            if(d.ShowDialog()!=DialogResult.OK)return;
            if(tools){adb=d.FileName;Scan();}else file.Text=d.FileName;
        }
    }
    Installer(){
        Text="Indie Soft  /  Установка";Font=new Font("Segoe UI",10);BackColor=ink;ForeColor=Color.White;
        AutoScaleMode=AutoScaleMode.Dpi;AutoScroll=true;ClientSize=new Size(694,608);StartPosition=FormStartPosition.CenterScreen;
        body.Size=new Size(684,543);Controls.Add(body);
        Place(new Label{Text="Indie Soft   /   Android TV",Font=new Font("Segoe UI",18,FontStyle.Bold)},28,14,630,44);
        Caption("01    Приставка в сети ADB",65);
        devices.DropDownStyle=ComboBoxStyle.DropDownList;devices.SelectedIndexChanged+=(o,e)=>{request.Clear();license.Clear();};
        Place(devices,30,96,330,32);Btn("Выбрать adb.exe",370,91,157,()=>Pick(true));Btn("Обновить",537,91,120,Scan);
        Caption("02    Закрытая сборка и контрольная сумма SHA-256",146);
        file.ReadOnly=request.ReadOnly=true;Place(file,30,180,462,30);Btn("Выбрать APK",502,175,155,()=>Pick(false));
        Place(hash,30,220,627,30);Btn("Установить",30,261,223,()=>Apply(true,false));Btn("Получить код без установки",263,261,394,()=>Apply(false,false));
        Caption("03    Код привязки для мастера",320);
        Place(request,30,356,462,30);Btn("Копировать",502,351,155,()=>{if(request.TextLength>0)try{Clipboard.SetText(request.Text);status.Text="Код скопирован.";}catch{request.SelectAll();request.Focus();}});
        Caption("04    Ответ мастера",411);Place(license,30,444,627,30);Btn("Активировать Indie Soft",30,490,627,()=>Apply(false,true));
        status.SetBounds(30,550,630,55);Controls.Add(status);status.Text="Укажите adb.exe из официальных Android SDK Platform Tools.";
        FormClosing+=(o,e)=>{if(!body.Enabled)e.Cancel=true;};
    }
    [STAThread] static int Main(string[] args){
        if(args.Contains("--self-test")){
            string id="IST1."+new string('a',64);
            return Wizard.Test() && Serial("tv:5555")&&!Serial("-s")&&!Serial("test & x")&&Token("IS1."+new string('A',96))&&!Token("IS1.invalid")&&Parse("Result: Bundle[{request="+id+"}]")==id?0:1;
        }
        Application.EnableVisualStyles();return StartWizard(args);
    }
}


