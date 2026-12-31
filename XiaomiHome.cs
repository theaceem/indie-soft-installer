using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;

internal partial class Installer {
    sealed partial class Wizard {
        const string StockPackage="com.google.android.apps.tv.launcherx";
        const string SetupPackage="com.google.android.tungsten.setupwraith";
        const string StockHome=StockPackage+"/.home.HomeActivity";
        const string SetupHome=SetupPackage+"/.RecoveryActivity";
        const string TestedBuild="UKG3.250107.001.V816.0.26.4.15.0.UZFAABX";
        const string HomeQuery="shell cmd package query-activities --brief -a android.intent.action.MAIN -c android.intent.category.HOME";
        const string HomeResolve="shell cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.HOME";
        static bool MatchXiaomi(string model,string device,string sdk,string build){
            return model=="MiTV-AFKR0"&&device=="jaws"&&sdk=="34"&&build==TestedBuild;
        }
        bool CompatibleXiaomi(string prefix){
            return MatchXiaomi(tools.Run(prefix+"shell getprop ro.product.model"),tools.Run(prefix+"shell getprop ro.product.device"),tools.Run(prefix+"shell getprop ro.build.version.sdk"),tools.Run(prefix+"shell getprop ro.build.display.id"));
        }
        static bool HasCandidate(string candidates,string component){
            return candidates.Split('\n').Any(x=>x.Trim()==component);
        }
        static int PackageState(string output){
            var m=Regex.Match(output,@"(?m)^\s*User 0:.*?installed=true.*?hidden=false.*?enabled=([01])(?:\s|$)");
            return m.Success?Int32.Parse(m.Groups[1].Value):-1;
        }
        int ReadState(string prefix,string package){
            return PackageState(tools.Run(prefix+"shell dumpsys package "+package));
        }
        bool CanSwitchXiaomi(string prefix){
            if(!CompatibleXiaomi(prefix))return false;
            if(tools.Run(prefix+"shell settings get global device_provisioned")!="1"||tools.Run(prefix+"shell settings get secure user_setup_complete")!="1")return false;
            if(tools.Run(prefix+"shell dpm list-owners")!="no owners")return false;
            var candidates=tools.Run(prefix+HomeQuery);
            return HasCandidate(candidates,StockHome)&&HasCandidate(candidates,SetupHome)&&HasCandidate(candidates,IndieHome)&&ReadState(prefix,StockPackage)>=0&&ReadState(prefix,SetupPackage)>=0;
        }
        string HomeForeground(string component){
            return @"(?m)^\s*topResumedActivity=.*"+Regex.Escape(component)+@"\b";
        }
        bool VerifyHomeSync(string prefix,string component){
            if(HomeComponent(tools.Run(prefix+HomeResolve))!=component)return false;
            tools.Run(prefix+"shell input keyevent KEYCODE_HOME");
            Thread.Sleep(1000);
            return Regex.IsMatch(tools.Run(prefix+"shell dumpsys activity activities"),HomeForeground(component));
        }
        async Task<bool> VerifyHome(string prefix,string component){
            return await Task.Run(()=>VerifyHomeSync(prefix,component));
        }
        static string StateCommand(string package,int state){
            if(state!=0&&state!=1)throw new InvalidOperationException();
            return "pm "+(state==1?"enable":"default-state")+" --user 0 "+package;
        }
        string RestoreCommands(int launcherState,int setupState){
            return StateCommand(StockPackage,launcherState)+"; "+StateCommand(SetupPackage,setupState)+"; input keyevent KEYCODE_HOME";
        }
        string Remote(string prefix,string script){
            return tools.Run(prefix+"shell \""+script+"\"");
        }
        void RestoreXiaomi(string prefix,int launcherState,int setupState){
            tools.Run(prefix+"shell "+StateCommand(StockPackage,launcherState));
            tools.Run(prefix+"shell "+StateCommand(SetupPackage,setupState));
            if(!HasCandidate(tools.Run(prefix+HomeQuery),StockHome)||!HasCandidate(tools.Run(prefix+HomeQuery),SetupHome))throw new InvalidOperationException("Штатные пакеты не подтверждены");
        }
        bool SwitchXiaomi(string prefix){
            if(!CanSwitchXiaomi(prefix))return false;
            int launcher=ReadState(prefix,StockPackage),setup=ReadState(prefix,SetupPackage);
            if(launcher<0||setup<0)return false;
            string marker="/data/local/tmp/indiesoft-home-"+Guid.NewGuid().ToString("N")+".commit";
            string restore=RestoreCommands(launcher,setup);
            string timer="nohup sh -c 'sleep 75; if [ ! -f "+marker+" ]; then "+restore+"; fi; rm -f "+marker+"' >/dev/null 2>&1 </dev/null & echo $!";
            bool changed=false,committed=false;
            try{
                // Independent on-device watchdog survives loss of the Windows ADB connection.
                string pid=Remote(prefix,timer);
                if(!Regex.IsMatch(pid,@"^\d+$"))return false;
                Remote(prefix,"kill -0 "+pid);
                var elapsed=Stopwatch.StartNew();
                changed=true;
                var first=tools.Run(prefix+"shell pm disable-user --user 0 "+StockPackage);
                if(!first.Contains("disabled-user")||elapsed.Elapsed.TotalSeconds>=42)throw new Exception();
                var second=tools.Run(prefix+"shell pm disable-user --user 0 "+SetupPackage);
                if(!second.Contains("disabled-user"))throw new Exception();
                if(!VerifyHomeSync(prefix,IndieHome)||elapsed.Elapsed.TotalSeconds>=50)throw new Exception();
                Remote(prefix,"kill -0 "+pid+" && touch "+marker);
                committed=true;
                return true;
            }finally{
                if(changed&&!committed){
                    try{RestoreXiaomi(prefix,launcher,setup);VerifyHomeSync(prefix,StockHome);}catch{}
                }
            }
        }
        static bool XiaomiModeTest(){
            return MatchXiaomi("MiTV-AFKR0","jaws","34",TestedBuild)&&!MatchXiaomi("MiTV-AFKR0","jaws","34","other")&&!MatchXiaomi("another","jaws","34",TestedBuild)&&PackageState(" User 0: installed=true hidden=false enabled=1 instant=false")==1&&PackageState(" User 0: installed=true hidden=false enabled=0 instant=false")==0&&PackageState(" User 0: installed=true hidden=false enabled=3 instant=false")==-1&&StateCommand(StockPackage,1).StartsWith("pm enable")&&StateCommand(SetupPackage,0).StartsWith("pm default-state")&&HasCandidate("priority=0\n"+IndieHome,IndieHome);
        }
        static void ApplyBrandIcon(Window dialog){
            try{
                using(var ico=System.Drawing.Icon.ExtractAssociatedIcon(typeof(Installer).Assembly.Location)){
                    if(ico!=null)dialog.Icon=Imaging.CreateBitmapSourceFromHIcon(ico.Handle,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                }
            }catch{}
        }
        bool ConfirmAction(string title,string body,string confirm){
            var dialog=new Window{Title=title,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=530,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,Background=Paint("#0B202D"),Foreground=Paint("#F6FAFF"),FontFamily=new FontFamily("Segoe UI")};
            if(window.IsLoaded)dialog.Owner=window;
            ApplyBrandIcon(dialog);
            var panel=new StackPanel{Margin=new Thickness(28,24,28,24)};
            panel.Children.Add(ConnectionText("INDIE SOFT",13,"#FFBF88"));
            panel.Children.Add(ConnectionText(title,26,"#F6FAFF"));
            panel.Children.Add(ConnectionText(body,16,"#C5D6E1"));
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
            var cancel=ConnectionButton("Отмена");cancel.IsCancel=true;cancel.Margin=new Thickness(0,0,10,0);
            var ok=ConnectionButton(confirm,true);
            cancel.Click+=(o,e)=>dialog.DialogResult=false;ok.Click+=(o,e)=>dialog.DialogResult=true;
            buttons.Children.Add(cancel);buttons.Children.Add(ok);panel.Children.Add(buttons);dialog.Content=panel;
            dialog.Loaded+=(o,e)=>cancel.Focus();
            return dialog.ShowDialog()==true;
        }
    }
}
