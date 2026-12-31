using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Markup;

internal partial class Installer {
    static int StartWizard(string[] args){
        var app=new Application();
        using(var tools=new Installer()){
            var wizard=new Wizard(tools,args.Contains("--demo"));
            return app.Run(wizard.window);
        }
    }
    sealed partial class Wizard {
        internal readonly Window window;
        readonly Installer tools;
        readonly bool demo;
        const string GuideUrl="https://docs.google.com/document/d/1SdDJ7vTrKwlj0P99GBNXuJ6ILGcYHrxhs1e7BiQGAIA/edit?usp=sharing";
        readonly ComboBox devices; readonly TextBox code;
        readonly Button next,more,back,expert;
        readonly ProgressBar bar;
        Uri endpoint;
        int page; bool busy; string session,order,serial,pendingDevice; bool homeVerified,restoreHome,restoreIndie; string homeNotice="";
        static readonly JavaScriptSerializer json=new JavaScriptSerializer();
        static readonly HttpClient client=CreateSecureClient();
        static HttpClient CreateSecureClient(){
            // Legacy .NET Framework executables otherwise default to obsolete TLS versions.
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
            return new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromMinutes(3),MaxResponseContentBufferSize=100663296};
        }
        T Get<T>(string name){return (T)window.FindName(name);}
        void Show(string name,bool value){Get<UIElement>(name).Visibility=value?Visibility.Visible:Visibility.Collapsed;}
        void Text(string name,string text){Get<TextBlock>(name).Text=text;Show(name,text.Length>0);}
        void Lock(bool value){busy=value;foreach(var e in new Control[]{Get<Button>("Customize"),Get<Button>("RestoreHome"),Get<Button>("RestoreIndie"),devices,code,next,back,more,expert,link,tv,provider})e.IsEnabled=!value;}
        static string Normalize(string s){return s.Trim().ToUpperInvariant().Replace("-","").Replace(" ","");}
        static bool GoodCode(string s){return Valid(Normalize(s),"[A-HJ-NP-Z2-9]{12}");}
        static Uri Server(string s){
            Uri u;
            if(!Uri.TryCreate(s,UriKind.Absolute,out u)||u.UserInfo!=""||u.Query!=""||u.Fragment!=""||u.AbsolutePath!="/")return null;
            return u.Scheme=="https"||(u.Scheme=="http"&&u.Host=="127.0.0.1")?u:null;
        }
        internal static bool Test(){
            if(HomeComponent("priority=2\ncom.google.android.apps.tv.launcherx/.home.HomeActivity")!="com.google.android.apps.tv.launcherx/.home.HomeActivity"||HomeComponent("No activity found")!=""||!EasyTest()||!XiaomiModeTest()||!RouteTest()||!PlaylistUrl("https://example.org/user.m3u?x=1&b=2")||PlaylistUrl("file:///bad")||PlaylistUrl("https://localhost/a")||!GoodCode("K7T4-M9XD-32PH")||GoodCode("123")||Server("http://example.org")!=null||Server("https://example.org")==null)return false;
            using(var t=new Installer()){
                var w=new Wizard(t,true); Func<string> result; var connection=w.ConnectionWindow(out result); if(connection.Content==null||result()!=null)return false; connection.Close();
                for(int n=0;n<5;n++)w.Render(n);w.ChannelPage();
                if(w.Get<Button>("RestoreIndie").Visibility!=Visibility.Collapsed)return false; w.ReadDock(Sample());w.DrawDock();
                if(w.selected.Count!=3||w.apps.Count!=8||w.Pins()!="a.tv,b.tv,c.tv")return false;
                var list=w.Get<StackPanel>("Available");
                var first=(CheckBox)list.Children[0];
                w.MovePin(list,first,"a.tv",2);
                if(w.Pins()!="b.tv,c.tv,a.tv"||list.Children[2]!=first||first.IsChecked!=true)return false;
                w.MovePin(list,first,"a.tv",0);
                if(w.Pins()!="a.tv,b.tv,c.tv"||list.Children[0]!=first)return false;
                w.selected.Clear();if(w.Pins()!="none")return false;
                w.window.Close();
                var live=new Wizard(t,false); if(live.Get<Button>("RestoreIndie").Visibility!=Visibility.Visible||live.Get<Button>("Guide").Visibility!=Visibility.Visible||!Uri.IsWellFormedUriString(GuideUrl,UriKind.Absolute))return false; live.Render(1); if(live.Get<Button>("RestoreIndie").Visibility!=Visibility.Collapsed)return false; live.window.Close();
            }
            return true;
        }
        internal Wizard(Installer t,bool preview){
            tools=t;demo=preview;
            string configured=Environment.GetEnvironmentVariable("INDIESOFT_SERVER");
            endpoint=Server(String.IsNullOrWhiteSpace(configured)?BuildEndpoint.Url:configured);
            using(var stream=typeof(Installer).Assembly.GetManifestResourceStream("Wizard.xaml"))window=(Window)XamlReader.Load(stream);
            ApplyBrandIcon(window);
            devices=Get<ComboBox>("Devices");code=Get<TextBox>("Code");next=Get<Button>("Next");more=Get<Button>("More");expert=Get<Button>("Expert");back=Get<Button>("Back");bar=Get<ProgressBar>("Progress");
            Get<Button>("Guide").Click+=(s,e)=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(GuideUrl){UseShellExecute=true});}catch{Text("Error","Не удалось открыть браузер. Инструкция доступна на странице релиза GitHub.");}};
            SetupTv();SetupDock();Get<Button>("RestoreHome").Click+=async(sender,e)=>{restoreHome=true;Render(1);Text("Info","Выберите приставку, где нужно вернуть стандартный главный экран.");await Scan(false);};Get<Button>("RestoreIndie").Click+=async(sender,e)=>{restoreIndie=true;Render(1);Text("Info","Выберите приставку с активированной Indie Soft.");await Scan(false);};expert.Click+=(s,e)=>{if(demo)window.Close();else tools.ShowDialog();};
            next.Click+=async(s,e)=>await Advance();
            back.Click+=(s,e)=>Render(page==5?1:page-1);
            more.Click+=async(s,e)=>{if(page==5){Render(onlyTv?0:4);return;}if(page==0){new Wizard(tools,true).window.ShowDialog();}else if(page==1){await Scan(true);}};
            window.Closing+=(s,e)=>e.Cancel=busy;
            if(demo){window.Title+=" · Демо";expert.Content="Выйти из демо";code.Text="K7T4-M9XD-32PH";}
            Render(0);
        }
        bool editing;
        readonly Dictionary<string,string> apps=new Dictionary<string,string>();
        readonly List<string> selected=new List<string>();
        static string Sample(){
            return "dock="+Convert.ToBase64String(Encoding.UTF8.GetBytes("v1\nb.tv\t2\tYouTube\na.tv\t1\tLampa\nc.tv\t3\tКинопоиск\nd.tv\t0\tZona\ne.tv\t0\tФайлы\nf.tv\t0\tБраузер\ng.tv\t0\tTelevizo\nh.tv\t0\tVLC\n"));
        }
        void SetupDock(){
            Get<Button>("Customize").Click+=async(s,e)=>{
                if(page==4){await OpenDock();return;}
                editing=true;Render(1);Text("Info","Выберите приставку с активированной Indie Soft.");await Scan(false);
            };
            Get<Button>("CancelDock").Click+=(s,e)=>CloseDock();
            Get<Button>("SaveDock").Click+=async(s,e)=>{
                busy=true;Get<Grid>("Editor").IsEnabled=false;
                try{
                    string args=DockCommand()+"setDock --arg "+Pins();
                    if(!demo&&!(await Task.Run(()=>tools.Run(args))).Contains("saved=true"))
                        throw new Exception();
                    CloseDock();Render(4);
                    Text("Info",demo?"В демо на приставке ничего не изменилось.":"Порядок сохранён. Откройте Indie Soft заново, чтобы увидеть изменения.");
                }catch{Text("Notice","Нет подтверждения от приставки. Проверьте подключение и список приложений.");}
                finally{Get<Grid>("Editor").IsEnabled=true;busy=false;}
            };
        }
        string Pins(){return selected.Count==0?"none":String.Join(",",selected);}
        string DockCommand(){
            string id=(string)devices.SelectedItem;
            if(!demo&&(id==null||!Serial(id)))throw new Exception();
            return "-s "+id+" "+Provider;
        }
        void CloseDock(){Show("Editor",false);Show("MainPane",true);}
        async Task OpenDock(){
            Lock(true);Text("Error","Читаем список приложений…");
            try{
                string cmd=DockCommand()+"dock";
                ReadDock(demo?Sample():await Task.Run(()=>tools.Run(cmd)));
                DrawDock();Show("MainPane",false);Show("Editor",true);Text("Error","");
            }catch{Text("Error","Проверьте подключение. Нужна активированная Indie Soft версии 0.3 или новее.");}
            finally{Lock(false);}
        }
        void ReadDock(string output){
            var match=Regex.Match(output,@"\bdock=([A-Za-z0-9+/]+=*)");
            var lines=Encoding.UTF8.GetString(Convert.FromBase64String(match.Groups[1].Value)).Split('\n');
            if(lines[0]!="v1")throw new FormatException();
            apps.Clear();selected.Clear();
            var order=new SortedDictionary<int,string>();
            foreach(string line in lines.Skip(1)){
                if(line=="")continue;
                var a=line.Split('\t');
                if(a.Length!=3||!Valid(a[0],"[A-Za-z0-9_.]+"))throw new FormatException();
                apps.Add(a[0],String.IsNullOrWhiteSpace(a[2])?a[0]:a[2]);
                int n=Int32.Parse(a[1]);if(n<0||n>6)throw new FormatException();
                if(n>0)order.Add(n,a[0]);
            }
            selected.AddRange(order.Values);
        }
        void MovePin(StackPanel list,CheckBox box,string id,int target){
            int from=selected.IndexOf(id);
            if(from<0||target<0||target>=selected.Count||from==target)return;
            selected.RemoveAt(from);selected.Insert(target,id);
            list.Children.Remove(box);list.Children.Insert(target,box);
            box.Focus();
        }
        void BindPin(StackPanel list,CheckBox box,string id){
            int from=-1,target=-1;
            double start=0;
            bool moving=false;
            Action reset=()=>{
                from=-1;moving=false;box.Tag=null;box.Cursor=Cursors.Hand;Panel.SetZIndex(box,0);
                foreach(UIElement item in list.Children)item.RenderTransform=Transform.Identity;
            };
            box.Click+=(s,e)=>{
                if(box.IsChecked==true)selected.Add(id);else selected.Remove(id);
                int pos=selected.Count-(box.IsChecked==true?1:0);
                if(list.Children.IndexOf(box)!=pos){
                    list.Children.Remove(box);list.Children.Insert(pos,box);
                }
                UpdateChoice();box.Focus();box.BringIntoView();
            };
            box.PreviewMouseLeftButtonDown+=(s,e)=>{
                if(box.IsChecked!=true||selected.Count<2)return;
                start=e.GetPosition(list).Y;target=from=selected.IndexOf(id);
            };
            box.PreviewMouseMove+=(s,e)=>{
                if(from<0||!box.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
                double dy=e.GetPosition(list).Y-start,h=box.ActualHeight;
                if(!moving&&Math.Abs(dy)<SystemParameters.MinimumVerticalDragDistance)return;
                moving=true;e.Handled=true;box.Tag="moving";box.Cursor=Cursors.SizeNS;Panel.SetZIndex(box,1);
                dy=Math.Max(-from*h,Math.Min((selected.Count-1-from)*h,dy));
                target=from+(int)Math.Round(dy/h);
                for(int i=0;i<selected.Count;i++){
                    double shift=i==from?dy:i>from&&i<=target?-h:i<from&&i>=target?h:0;
                    list.Children[i].RenderTransform=new TranslateTransform(0,shift);
                }
            };
            box.PreviewMouseLeftButtonUp+=(s,e)=>{
                if(!moving){from=-1;return;}
                e.Handled=true;
                Point p=e.GetPosition(list);
                reset();box.ReleaseMouseCapture();
                if(p.X>=0&&p.X<=list.ActualWidth&&p.Y>=0&&p.Y<=list.ActualHeight)
                    MovePin(list,box,id,target);
            };
            box.LostMouseCapture+=(s,e)=>{if(from>=0)reset();};
            box.PreviewKeyDown+=(s,e)=>{
                if(from>=0&&e.Key==Key.Escape){reset();box.ReleaseMouseCapture();e.Handled=true;}
                if(from<0&&Keyboard.Modifiers==System.Windows.Input.ModifierKeys.Control&&(e.Key==Key.Up||e.Key==Key.Down)){
                    MovePin(list,box,id,selected.IndexOf(id)+(e.Key==Key.Up?-1:1));e.Handled=true;
                }
            };
        }
        void UpdateChoice(){
            bool full=selected.Count>=6;
            foreach(var box in Get<StackPanel>("Available").Children.OfType<CheckBox>())
                box.IsEnabled=!full||box.IsChecked==true;
            Text("Notice",full?"Чтобы выбрать другое приложение, сначала снимите одну галочку.":"");
        }
        void DrawDock(){
            var list=Get<StackPanel>("Available");
            list.Children.Clear();Get<ScrollViewer>("AppScroll").ScrollToTop();
            Text("DockTitle","Что показать на главном экране?");
            Text("Intro","Выберите до 6 приложений. Перетащите их в нужном порядке.");
            foreach(string id in selected.Concat(apps.Keys.Except(selected).OrderBy(k=>apps[k]))){
                var box=new CheckBox{Content=apps[id],IsChecked=selected.Contains(id)};
                BindPin(list,box,id);
                list.Children.Add(box);
            }
            if(apps.Count==0){
                list.Children.Add(new TextBlock{Text="На приставке пока нет других приложений.",Margin=new Thickness(16),FontSize=17});
                Text("Intro","На главном экране останется Indie TV.");
            }
            UpdateChoice();
        }
        void Render(int n){
            page=n;link.Clear();Show("Customize",n==0||n==4);if(n==0){editing=false;restoreHome=false;restoreIndie=false;homeNotice="";homeVerified=false;}Show("RestoreHome",n==0&&!demo);Show("RestoreIndie",n==0&&!demo);Show("Playlist",false);Show("Tv",n==0);if(n==0)onlyTv=false;
            string[] headings={"Настроим","Выберите","Введите","Устанавливаем","Всё готово"};
            string[] accents={"Indie Soft","приставку","одноразовый код","Indie Soft",""};
            string[] tips={"Подключите компьютер и приставку к одной сети Wi-Fi. Возьмите пульт.","Выберите свою приставку из подключённых к компьютеру устройств.",demo?"Для демо мы подставили пример кода.":"Введите код, который прислал мастер. Он подходит для одной приставки.","Проверяем код заказа…",demo?"Демо завершено. На приставке ничего не изменилось.":homeVerified?"Готово! Кнопка «Домой» открывает Indie Soft. Теперь можно выключить отладку.":String.IsNullOrEmpty(homeNotice)?"Откройте Indie Soft в приложениях на телевизоре.":homeNotice};
            Text("Title",headings[n]);Text("Accent",accents[n]);Text("Info",tips[n]);Text("Error","");
            Show("Devices",n==1);Show("Field",n==2);Show("Progress",n==3);Show("Back",n==1||n==2);
            Show("More",n==1&&!demo||n==0&&!demo);
            more.Content=n==0?"Посмотреть демо":"Подключить приставку";
            next.Content=new[]{"Начать    →","Продолжить    →",demo?"Продолжить    →":"Установить    →","","Закрыть"}[n];
            Show("Next",n!=3);
            Text("Step",n==4?"Готово":"Шаг "+(n+1)+" из 4");
            var dots=Get<StackPanel>("Dots");dots.Children.Clear();
            for(int i=0;i<4;i++){
                bool on=i==Math.Min(3,n);
                dots.Children.Add(new Border{Background=on?(Brush)window.Resources["gold"]:Brushes.SlateGray,CornerRadius=new CornerRadius(4),Margin=new Thickness(4),Height=7,Width=on?27:7});
            }
            if(SystemParameters.ClientAreaAnimation){
                Get<StackPanel>("Panel").BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(280)));
                var lift=new DoubleAnimation(0,-7,TimeSpan.FromSeconds(1.45)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
                Get<System.Windows.Shapes.Path>("Mark").RenderTransform.BeginAnimation(TranslateTransform.YProperty,n==3?lift:null);
            }
            if(n==2)code.Focus();
        }
        async Task Scan(bool select){
            if(demo){devices.Items.Clear();devices.Items.Add("Xiaomi TV Box S  ·  2-е поколение");devices.SelectedIndex=0;return;}
            LocateAdb();
            string target=null;
            if(select||!File.Exists(tools.adb))target=AdbDialog();
            devices.Items.Clear();Lock(true);Text("Error","");
            try{
                if(!File.Exists(tools.adb))throw new Exception("Установите компонент подключения из Google Platform Tools.");
                if(target!=null)await Task.Run(()=>tools.Run("connect "+target));
                var result=await Task.Run(()=>tools.Run("devices"));
                foreach(string line in result.Split('\n')){
                    string[] a=Regex.Split(line.Trim(),@"\s+");
                    if(a.Length==2&&a[1]=="device"&&Serial(a[0]))devices.Items.Add(a[0]);
                }
                if(devices.Items.Count==1)devices.SelectedIndex=0;
                if(devices.Items.Count==0)Text("Error","Нажмите «Подключить приставку», введите IP (порт 5555 подставится сам) и подтвердите доступ на телевизоре.");
            }catch(Exception e){Text("Error",e.Message);}
            finally{next.Content=devices.Items.Count==0?"Повторить поиск":"Продолжить    →";Lock(false);}
        }
        async Task Advance(){
            if(busy)return;
            if(page==5){await ConnectTv();return;}if(page==4){window.Close();return;}
            if(page==0){Render(1);await Scan(false);return;}
            if(page==1){
                if(devices.Items.Count==0){await Scan(false);return;}
                if(devices.SelectedIndex<0){Text("Error","Выберите приставку.");return;}
                if(restoreHome){await RestoreDefaultHome();return;}if(restoreIndie){await RestoreIndieHome();return;}if(editing){await OpenDock();return;}if(onlyTv){ChannelPage();return;}
                if(!demo&&endpoint==null&&!String.IsNullOrEmpty(BuildEndpoint.ManifestUrl)){
                    Lock(true);Text("Info","Проверяем адрес сервера Indie Soft…");
                    try{endpoint=await RoutedServer();}catch{}finally{Lock(false);}
                }
                if(!demo&&endpoint==null){Text("Error","Сервер Indie Soft временно недоступен. Повторите попытку позже.");return;}
                Render(2);return;
            }
            if(page!=2)return;
            string input=Normalize(code.Text);
            if(!GoodCode(input)){Text("Error","Проверьте код. В нём должно быть 12 букв и цифр.");return;}
            string id=(string)devices.SelectedItem;
            if(!demo&&!ConfirmAction("Установить Indie Soft","Приставка: "+id+"\nСервер: "+endpoint.Host+"\nПродолжайте только если доверяете этому серверу.","Установить"))return;
            Lock(true);Render(3);bar.Value=0;
            try{
                if(demo){
                    foreach(string s in new[]{"Проверяем код…","Загружаем вашу сборку…","Устанавливаем на приставку…","Получаем лицензию…"}){
                        Text("Info",s);
                        for(int i=0;i<25;i++){await Task.Delay(45);bar.Value++;}
                    }
                }else { await Install(id,input); await ConfigureHome(id); }
                ChannelPage();
            }catch(Exception e){
                Render(2);Text("Error",e is InvalidOperationException?e.Message:"Не удалось завершить установку. Проверьте подключение и повторите с тем же кодом.");
            }finally{Lock(false);}
        }
        async Task RestoreIndieHome(){
            string id=(string)devices.SelectedItem;
            if(!Serial(id))return;
            Lock(true);
            try{
                string prefix="-s "+id+" ";
                // The app returns dock data only for an active device license.
                ReadDock(await Task.Run(()=>tools.Run(prefix+Provider+"dock")));
                string candidates=await Task.Run(()=>tools.Run(prefix+HomeQuery));
                if(!candidates.Split('\n').Any(x=>x.Trim()==IndieHome))throw new Exception();
                if(!ConfirmAction("Вернуть Indie Soft","Сделать уже активированную Indie Soft главным экраном? Новая лицензия и код установки не нужны. При необходимости можно вернуть Android TV.","Вернуть Indie Soft"))return;
                await ConfigureHome(id);
                if(homeVerified)Render(4);
                else Text("Error","Не удалось назначить кнопку «Домой». Indie Soft и лицензия сохранены. Повторите попытку или верните Android TV.");
            }catch{Text("Error","Не удалось подтвердить активированную Indie Soft. Проверьте приставку и лицензию; новый код автоматически не запрашивается.");}
            finally{Lock(false);}
        }
        async Task RestoreDefaultHome(){
            string id=(string)devices.SelectedItem;
            if(!Serial(id))return;
            if(!ConfirmAction("Вернуть Android TV","Вернуть штатный экран на выбранной приставке? На совместимой Xiaomi штатные приложения будут снова включены. Indie Soft и его данные останутся установленными.","Вернуть Android TV"))return;
            Lock(true);
            try{
                string prefix="-s "+id+" ";
                if(await Task.Run(()=>CompatibleXiaomi(prefix))){
                    await Task.Run(()=>RestoreXiaomi(prefix,1,0));
                }
                string candidates=await Task.Run(()=>tools.Run(prefix+HomeQuery));
                if(candidates.Split('\n').Any(x=>x.Trim()==StockHome)){
                    await Task.Run(()=>tools.Run(prefix+"shell cmd package set-home-activity --user 0 "+StockHome));
                    if(!await VerifyHome(prefix,StockHome))throw new Exception();
                    Render(0);Text("Info","Android TV восстановлен. Кнопка «Домой» проверена. Indie Soft остался обычным приложением.");
                }else{await Task.Run(()=>tools.Run(prefix+"shell am start -a android.settings.HOME_SETTINGS"));Text("Info","Выберите штатный главный экран в настройках ТВ.");}
            }catch{Text("Error","Не удалось подтвердить восстановление. Подключите устройство повторно и нажмите «Вернуть Android TV». Не удаляйте приложения.");}
            finally{Lock(false);}
        }
        const string IndieHome="studio.indiesoft.tv/.Home";
        static string HomeComponent(string output){
            return output.Split('\n').Select(x=>x.Trim()).LastOrDefault(x=>Regex.IsMatch(x,@"^[A-Za-z0-9_.]+/[A-Za-z0-9_.]+$"))??"";
        }
        async Task ConfigureHome(string id){
            homeVerified=false;homeNotice="";
            string prefix="-s "+id+" ",old="";
            Text("Info","Настраиваем кнопку «Домой»…");
            try{
                old=HomeComponent(await Task.Run(()=>tools.Run(prefix+HomeResolve)));
                if(String.IsNullOrEmpty(old))throw new Exception();
                await Task.Run(()=>tools.Run(prefix+"shell cmd package set-home-activity --user 0 "+IndieHome));
                homeVerified=await VerifyHome(prefix,IndieHome);
            }catch{}
            if(!homeVerified && old==StockHome){
                bool compatible=false;
                try{compatible=await Task.Run(()=>CanSwitchXiaomi(prefix));}catch{}
                if(compatible && ConfirmAction("Indie Soft вместо Android TV","На этой прошивке Xiaomi кнопка «Домой» работает с Indie Soft только после отключения двух штатных пакетов Google TV. Они останутся в системе. Установщик проверит Home и автоматически вернёт исходное состояние при сбое. Чтобы вернуть обычный экран позже, запустите установщик и нажмите «Вернуть Android TV».","Включить режим Indie Soft")){
                    Text("Info","Проверяем совместимый режим Xiaomi…");
                    try{homeVerified=await Task.Run(()=>SwitchXiaomi(prefix));}catch{}
                }
            }
            if(!homeVerified){
                if(!String.IsNullOrEmpty(old)&&old!=IndieHome)try{await Task.Run(()=>tools.Run(prefix+"shell cmd package set-home-activity --user 0 "+old));}catch{}
                homeNotice="Установка и лицензия готовы. Прошивка не разрешила назначить Indie Soft кнопкой «Домой» или режим был отменён. Он доступен из списка приложений. Чтобы вернуть штатный Home, нажмите «Вернуть Android TV».";
                try{await Task.Run(()=>tools.Run(prefix+"shell am start -n "+IndieHome));}catch{}
            }
        }
        async Task<byte[]> Post(string route,object body){
            using(var data=new StringContent(json.Serialize(body),Encoding.UTF8,"application/json"))
            using(var reply=await client.PostAsync(new Uri(endpoint,route),data)){
                if(!reply.IsSuccessStatusCode)throw new InvalidOperationException("Сервер отклонил запрос. Проверьте срок кода и выбранную приставку.");
                return await reply.Content.ReadAsByteArrayAsync();
            }
        }
        static string Value(byte[] data,string name){
            var obj=json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(Encoding.UTF8.GetString(data));
            return obj[name] as string;
        }
        async Task Install(string id,string input){
            string prefix="-s "+id+" ";
            if(await Task.Run(()=>tools.Run(prefix+"shell getprop ro.build.version.sdk"))!="34"||
               !(await Task.Run(()=>tools.Run(prefix+"shell pm list features"))).Contains("feature:android.software.leanback"))
                throw new InvalidOperationException("Поддерживается Android TV 14. Код ещё не использован.");
            if(input!=order){
                byte[] secret=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(secret);
                session=BitConverter.ToString(secret).Replace("-","").ToLowerInvariant();order=input;serial=id;pendingDevice=null;
            }
            if(id!=serial)throw new InvalidOperationException("Выберите исходную приставку.");
            if(pendingDevice==null){
                string sha=Value(await Post("redeem",new {code=input,session=session}),"sha");
                Text("Info","Загружаем вашу сборку…");bar.Value=22;
                byte[] apk=await Post("download",new {session=session});
                string temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".apk");
                try{
                    using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(apk,0,apk.Length);
                    if(!Valid(sha,"[a-fA-F0-9]{64}")||!String.Equals(sha,Digest(temp),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Ошибка проверки файла. Установка отменена.");
                    Text("Info","Устанавливаем на приставку…");bar.Value=55;
                    var result=await Task.Run(()=>tools.Run(prefix+"install -r \""+temp+"\""));
                    if(!Regex.IsMatch(result,@"(?m)^Success\s*$"))throw new InvalidOperationException("Приставка не подтвердила установку.");
                }finally{File.Delete(temp);}
                Text("Info","Получаем лицензию для приставки…");bar.Value=83;
                pendingDevice=Parse(await Task.Run(()=>tools.Run(prefix+Provider+"request")));
            }
            string device=Parse(await Task.Run(()=>tools.Run(prefix+Provider+"request")));
            if(device!=pendingDevice)throw new InvalidOperationException("Ключ приставки изменился. Обратитесь к мастеру.");
            string challenge=Value(await Post("challenge",new {session=session}),"challenge");
            if(challenge==null||!Valid(challenge,"[a-f0-9]{64}"))throw new InvalidOperationException("Invalid device challenge.");
            string proofOutput=await Task.Run(()=>tools.Run(prefix+Provider+"prove --arg "+challenge));
            var proofMatch=Regex.Match(proofOutput,@"\bproof=([A-Za-z0-9_-]{80,160})\.([A-Za-z0-9_-]{70,120})(?=[,}\s]|$)");
            if(!proofMatch.Success)throw new InvalidOperationException("Device proof unavailable. Update Indie Soft APK.");
            string license=Value(await Post("license",new {session=session,device=device,publicKey=proofMatch.Groups[1].Value,proof=proofMatch.Groups[2].Value}),"license");
            if(!Token(license)||!(await Task.Run(()=>tools.Run(prefix+Provider+"activate --arg "+license))).Contains("activated=true"))
                throw new InvalidOperationException("Приставка не подтвердила активацию. Обратитесь к мастеру.");
            bar.Value=100;
        }
    }
}
