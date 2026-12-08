using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Shunya;
static class Program {
    [STAThread] static void Main() {
        ApplicationConfiguration.Initialize();
        using var mutex=new Mutex(true,@"Local\ShunyaBrowser-0.1",out bool first);
        if(first) Application.Run(new Browser());
        else MessageBox.Show("SHŪNYA is already open.");
    }
}
sealed class Bookmark {
    public string Title {get;set;}="";
    public string Url {get;set;}="";
}
sealed class Preferences {
    public bool Vertical {get;set;}=true;
    public bool AutoSleep {get;set;}=true;
    public int SleepMinutes {get;set;}=5;
    public bool Dark {get;set;}=true;
    public List<Bookmark> Bookmarks {get;set;}=new();
}
sealed class Tab {
    public string Url="about:blank",Title="New tab",Space="General",Profile="Strict";
    public WebView2? View;
    public DateTime LastUsed=DateTime.UtcNow;
    public bool KeepAwake, Sleeping, Suspending, Loading;
    public int Downloads;
}
sealed class Browser:Form {
    static readonly Color Bg=Color.FromArgb(25,25,27), Side=Color.FromArgb(33,33,35), Card=Color.FromArgb(48,48,50), TextColor=Color.FromArgb(237,236,231), Muted=Color.FromArgb(170,170,166);
    readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Shunya");
    readonly string sessionDir;
    readonly List<Tab> tabs=new();
    readonly HashSet<string> exceptions=new(StringComparer.OrdinalIgnoreCase);
    readonly List<string> spaces=new(){"General"};
    readonly Preferences prefs;
    readonly Panel sidebar=new(), bar=new(), page=new(), tabHost=new(), horizontal=new(), start=new();
    readonly FlowLayoutPanel rows=new(), tools=new(), sideTop=new(), horizontalRows=new(), sideBottom=new();
    readonly TextBox address=new(), search=new();
    readonly Label status=new(), privacyLabel=new(), homeTitle=new();
    readonly ComboBox workspace=new();
    readonly ToolTip tip=new();
    readonly System.Windows.Forms.Timer idle=new(){Interval=30000};
    CoreWebView2Environment? env;
    Tab? active, split;
    bool busy,closing,compact,full,refreshing,cleanupComplete;
    FormWindowState oldWindowState;
    Button? back,forward,refresh,star;
    public Browser(){
        Text="SHŪNYA";Font=new Font("Segoe UI",10);MinimumSize=new Size(820,540);Size=new Size(1260,820);WindowState=FormWindowState.Maximized;BackColor=Bg;ForeColor=TextColor;KeyPreview=true;
        Directory.CreateDirectory(root);
        sessionDir=Path.Combine(root,"RuntimeSessions",Guid.NewGuid().ToString("N"));
        prefs=Load();
        BuildUi();
        idle.Tick+=async (_,_)=>await SleepIdle();
        Resize+=(_,_)=>LayoutUi();
        Shown+=async (_,_)=>{idle.Start();await NewTab();};
        FormClosing+=CloseRequested;
        FormClosed+=(_,_)=>{idle.Dispose();tip.Dispose();};
    }
    Preferences Load(){try{var p=Path.Combine(root,"preferences-v2.json");if(File.Exists(p)){var x=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(p));if(x!=null&&x.Bookmarks!=null){x.Bookmarks=x.Bookmarks.Where(b=>b!=null&&IsWeb(b.Url)).ToList();x.SleepMinutes=Math.Clamp(x.SleepMinutes,1,60);return x;}}}catch{}return new();}
    void Save(){try{string p=Path.Combine(root,"preferences-v2.json");File.WriteAllText(p+".tmp",JsonSerializer.Serialize(prefs,new JsonSerializerOptions{WriteIndented=true}));File.Move(p+".tmp",p,true);}catch(Exception e){status.Text="Preferences could not be saved: "+e.Message;}}
    static bool IsWeb(string? u)=>Uri.TryCreate(u,UriKind.Absolute,out var x)&&(x.Scheme=="https"||x.Scheme=="http")&&!string.IsNullOrEmpty(x.Host)&&string.IsNullOrEmpty(x.UserInfo);
    static string Host(string u)=>Uri.TryCreate(u,UriKind.Absolute,out var x)?x.IdnHost:"";
    static string Normalize(string s){s=s.Trim();if(s.Length==0)return "about:blank";if(IsWeb(s))return s;if(s.Contains("://")||s.StartsWith("javascript:",StringComparison.OrdinalIgnoreCase)||s.StartsWith("file:",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Enter a valid HTTP or HTTPS address.");if(!s.Any(char.IsWhiteSpace)&&s.Contains('.')&&IsWeb("https://"+s))return "https://"+s;return "https://duckduckgo.com/?q="+Uri.EscapeDataString(s);}
    Button MakeButton(string label,string hint,Action action,int width=40){var b=new Button{Text=label,Width=width,Height=36,FlatStyle=FlatStyle.Flat,BackColor=Side,ForeColor=TextColor,Margin=new Padding(2),TabStop=true,Cursor=Cursors.Hand};b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Card;b.Click+=(_,_)=>action();tip.SetToolTip(b,hint);b.AccessibleName=hint;return b;}
    Label Label(string s,int size,Color color)=>new(){Text=s,Font=new Font("Segoe UI",size),ForeColor=color,AutoSize=false};
    void BuildUi(){
        foreach(var p in new[]{sidebar,bar,horizontal}){p.BackColor=Side;Controls.Add(p);}
        page.BackColor=Bg;Controls.Add(page);page.Controls.Add(tabHost);tabHost.BackColor=Bg;tabHost.Dock=DockStyle.Fill;tabHost.Controls.Add(start);
        start.BackColor=Color.FromArgb(236,235,229);start.Dock=DockStyle.Fill;
        homeTitle.Text="śūnya.";homeTitle.Font=new Font("Georgia",50);homeTitle.ForeColor=Color.FromArgb(37,37,35);homeTitle.TextAlign=ContentAlignment.MiddleCenter;start.Controls.Add(homeTitle);
        var sub=Label("Remember what matters. Forget the rest.",12,Color.DimGray);sub.TextAlign=ContentAlignment.MiddleCenter;start.Controls.Add(sub);
        search.Font=new Font("Segoe UI",16);search.PlaceholderText="Search or enter a URL";search.BorderStyle=BorderStyle.FixedSingle;start.Controls.Add(search);
        search.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;_=Navigate(search.Text);}};
        start.Resize+=(_,_)=>{int w=Math.Min(540,Math.Max(160,start.Width-50)), y=Math.Max(0,start.Height/2-108);homeTitle.SetBounds(0,y,start.Width,86);sub.SetBounds(0,y+86,start.Width,36);search.SetBounds((start.Width-w)/2,y+142,w,38);};
        tools.FlowDirection=FlowDirection.LeftToRight;tools.WrapContents=false;tools.BackColor=Side;bar.Controls.Add(tools);
        tools.Controls.Add(MakeButton("☰","Toggle sidebar / compact mode",ToggleCompact));
        back=MakeButton("←","Back (Alt+Left)",()=>Go(-1));forward=MakeButton("→","Forward (Alt+Right)",()=>Go(1));refresh=MakeButton("↻","Reload (Ctrl+R)",Reload);tools.Controls.AddRange(new Control[]{back,forward,refresh});
        address.Font=new Font("Segoe UI",12);address.BackColor=Bg;address.ForeColor=TextColor;address.BorderStyle=BorderStyle.FixedSingle;address.PlaceholderText="Search or enter a URL";bar.Controls.Add(address);
        address.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;_=Navigate(address.Text);}};
        var right=new FlowLayoutPanel{FlowDirection=FlowDirection.LeftToRight,WrapContents=false,BackColor=Side,Name="right"};bar.Controls.Add(right);
        star=MakeButton("☆","Save bookmark (Ctrl+D)",BookmarkCurrent);right.Controls.Add(star);right.Controls.Add(MakeButton("＋","New tab (Ctrl+T)",()=>_=NewTab()));right.Controls.Add(MakeButton("⋯","Browser menu",ShowMenu));
        privacyLabel.ForeColor=Muted;privacyLabel.Font=new Font("Segoe UI",9);privacyLabel.TextAlign=ContentAlignment.MiddleLeft;bar.Controls.Add(privacyLabel);
        sideTop.FlowDirection=FlowDirection.TopDown;sideTop.WrapContents=false;sideTop.BackColor=Side;sidebar.Controls.Add(sideTop);
        var brand=Label("S H Ū N Y A",16,TextColor);brand.Width=220;brand.Height=48;brand.TextAlign=ContentAlignment.MiddleLeft;sideTop.Controls.Add(brand);
        workspace.DropDownStyle=ComboBoxStyle.DropDownList;workspace.Width=215;workspace.BackColor=Card;workspace.ForeColor=TextColor;workspace.Items.AddRange(spaces.Cast<object>().ToArray());workspace.SelectedIndex=0;sideTop.Controls.Add(workspace);
        workspace.SelectedIndexChanged+=async (_,_)=>{if(refreshing||busy)return;var s=workspace.SelectedItem?.ToString();if(s==null)return;var t=tabs.FirstOrDefault(x=>x.Space==s);if(t==null)await NewTab(space:s);else await Select(t);};
        sideTop.Controls.Add(MakeButton("＋ New tab","New tab (Ctrl+T)",()=>_=NewTab(),215));
        rows.FlowDirection=FlowDirection.TopDown;rows.WrapContents=false;rows.AutoScroll=true;sidebar.Controls.Add(rows);
        sideBottom.FlowDirection=FlowDirection.TopDown;sideBottom.WrapContents=false;sidebar.Controls.Add(sideBottom);
        sideBottom.Controls.Add(MakeButton("Bookmarks","Saved bookmarks",ShowBookmarks,215));sideBottom.Controls.Add(MakeButton("New workspace","Create a session workspace",NewWorkspace,215));sideBottom.Controls.Add(MakeButton("Settings","Settings",Settings,215));status.ForeColor=Muted;status.Font=new Font("Segoe UI",9);sidebar.Controls.Add(status);
        horizontalRows.WrapContents=false;horizontalRows.AutoScroll=true;horizontalRows.Dock=DockStyle.Fill;horizontal.Controls.Add(horizontalRows);
        LayoutUi();UpdateChrome();
    }
    void LayoutUi(){
        int w=ClientSize.Width,h=ClientSize.Height;bool side=prefs.Vertical&&!compact&&!full,topTabs=!prefs.Vertical&&!compact&&!full;
        int sw=side?240:0, bh=full?0:64, th=topTabs?44:0;
        sidebar.Visible=side;horizontal.Visible=topTabs;bar.Visible=!full;
        sidebar.SetBounds(0,0,sw,h);horizontal.SetBounds(sw,0,w-sw,th);bar.SetBounds(sw,th,w-sw,bh);page.SetBounds(sw+(!full?5:0),bh+th,w-sw-(!full?10:0),h-bh-th-(!full?5:0));
        tools.SetBounds(5,5,174,42);var right=bar.Controls["right"]!;right.SetBounds(Math.Max(180,bar.Width-140),5,136,42);address.SetBounds(180,8,Math.Max(50,bar.Width-325),30);privacyLabel.SetBounds(180,39,Math.Max(50,bar.Width-190),20);
        sideTop.SetBounds(10,7,220,132);rows.SetBounds(10,145,220,Math.Max(30,h-305));sideBottom.SetBounds(10,Math.Max(180,h-150),220,120);status.SetBounds(13,Math.Max(200,h-27),217,23);
        LayoutViews();
    }
    void LayoutViews(){
        foreach(var t in tabs)if(t.View!=null){bool visible=t==active||t==split;t.View.Visible=visible;if(visible){int half=tabHost.Width/2;t.View.SetBounds(t==split?half:0,0,split!=null?(t==split?tabHost.Width-half:half):tabHost.Width,tabHost.Height);t.View.BringToFront();}}
        start.Visible=active?.View==null&&split==null;if(start.Visible)start.BringToFront();
    }
    void RebuildTabs(){
        refreshing=true;
        try{
            var s=active?.Space??workspace.SelectedItem?.ToString()??"General";if(workspace.Items.Count!=spaces.Count){workspace.Items.Clear();workspace.Items.AddRange(spaces.Cast<object>().ToArray());}workspace.SelectedItem=s;
            foreach(var panel in new[]{rows,horizontalRows}){panel.SuspendLayout();while(panel.Controls.Count>0)panel.Controls[0].Dispose();foreach(var t in tabs.Where(x=>x.Space==s)){
                int width=panel==rows?214:170;var item=new Panel{Width=width,Height=38,Margin=new Padding(1,2,1,2),BackColor=t==active?Card:Side};
                var b=MakeButton((t.Sleeping?"○ ":t.KeepAwake?"◆ ":"")+(t.Title.Length>24?t.Title[..24]+"…":t.Title),t.Url,()=>_=Select(t),width-33);b.BackColor=item.BackColor;b.TextAlign=ContentAlignment.MiddleLeft;b.SetBounds(0,0,width-32,36);
                var close=MakeButton("×","Close tab",()=>_=CloseTab(t),30);close.BackColor=item.BackColor;close.SetBounds(width-32,0,30,36);item.Controls.AddRange(new Control[]{b,close});
                var menu=new ContextMenuStrip();menu.Items.Add(t.KeepAwake?"Allow automatic sleep":"Keep awake",null,(_,_)=>{t.KeepAwake=!t.KeepAwake;if(t.KeepAwake)Wake(t);RebuildTabs();});menu.Items.Add("Unload tab…",null,(_,_)=>Discard(t));menu.Items.Add("Move to workspace…",null,(_,_)=>Move(t));menu.Items.Add("Open beside current",null,async (_,_)=>await SplitWith(t));item.ContextMenuStrip=b.ContextMenuStrip=menu;item.Disposed+=(_,_)=>menu.Dispose();panel.Controls.Add(item);
            }panel.ResumeLayout();}
        }finally{refreshing=false;}
    }
    void UpdateChrome(bool updateAddress=true){if(IsDisposed||closing)return;var c=active?.View?.CoreWebView2;if(updateAddress&&!address.Focused)address.Text=active?.Url=="about:blank"?"":active?.Url??"";back!.Enabled=c?.CanGoBack==true;forward!.Enabled=c?.CanGoForward==true;refresh!.Enabled=c!=null;privacyLabel.Text=active==null?"SESSION PRIVACY":$"SESSION PRIVACY  ·  {(active.Profile=="Strict"?"Strict tracking prevention":"Balanced for this site")}  ·  {(active.Url.StartsWith("https://")?"HTTPS":active.Url.StartsWith("http://")?"HTTP — not encrypted":"New tab")}";star!.Text=prefs.Bookmarks.Any(b=>b.Url==active?.Url)?"★":"☆";status.Text=$"{tabs.Count} tabs  /  {tabs.Count(t=>t.View!=null)} loaded  /  {tabs.Count(t=>t.Sleeping)} sleeping";Text=(active?.Title??"New tab")+" — SHŪNYA";RebuildTabs();}
    async Task NewTab(string url="about:blank",string? space=null){if(busy||closing)return;var t=new Tab{Url=url,Title=url=="about:blank"?"New tab":Host(url),Space=space??active?.Space??"General"};tabs.Add(t);await Select(t);if(url=="about:blank"){address.Focus();address.SelectAll();}}
    async Task Select(Tab t){if(busy||closing||!tabs.Contains(t))return;busy=true;try{if(split==t)split=null;if(active!=null&&active!=t)active.LastUsed=DateTime.UtcNow;active=t;t.LastUsed=DateTime.UtcNow;address.Text=t.Url=="about:blank"?"":t.Url;await Ensure(t);Wake(t);LayoutViews();UpdateChrome(false);if(t.View!=null)t.View.Focus();else search.Focus();}finally{busy=false;}}
    string ProfileFor(string u)=>exceptions.Contains(Host(u))?"Balanced":"Strict";
    async Task Ensure(Tab t, bool popup=false){
        if(t.View!=null||(!popup&&t.Url=="about:blank"))return;
        try{
            env??=await CoreWebView2Environment.CreateAsync(null,sessionDir);
            if(closing||!tabs.Contains(t))return;
            t.Profile=ProfileFor(t.Url);
            var w=new WebView2{Visible=false,DefaultBackgroundColor=Color.White};t.View=w;tabHost.Controls.Add(w);_=w.Handle;
            var o=env.CreateCoreWebView2ControllerOptions();o.ProfileName=t.Profile;o.IsInPrivateModeEnabled=true;
            await w.EnsureCoreWebView2Async(env,o);
            if(closing||t.View!=w)return;
            var c=w.CoreWebView2;c.Profile.PreferredTrackingPreventionLevel=t.Profile=="Strict"?CoreWebView2TrackingPreventionLevel.Strict:CoreWebView2TrackingPreventionLevel.Balanced;
            c.Settings.AreHostObjectsAllowed=false;c.Settings.IsWebMessageEnabled=false;c.Settings.IsPasswordAutosaveEnabled=false;c.Settings.IsGeneralAutofillEnabled=false;c.Settings.AreBrowserAcceleratorKeysEnabled=false;
            c.NavigationStarting+=(_,e)=>{if(!IsWeb(e.Uri)&&e.Uri!="about:blank"){e.Cancel=true;return;}if(IsWeb(e.Uri)&&ProfileFor(e.Uri)!=t.Profile){e.Cancel=true;var u=e.Uri;BeginInvoke(new Action(async()=>{if(t.View!=w||closing)return;if(t.Downloads>0){MessageBox.Show("Finish this tab's downloads before changing its privacy profile.");return;}if(!ConfirmReload(t))return;DisposeView(t);t.Url=u;await Ensure(t);LayoutViews();UpdateChrome();}));}};
            c.SourceChanged+=(_,_)=>{if(t.View==w){t.Url=c.Source;if(t==active&&!address.Focused)address.Text=t.Url=="about:blank"?"":t.Url;UpdateChrome(false);}};
            c.DocumentTitleChanged+=(_,_)=>{if(t.View==w){t.Title=string.IsNullOrWhiteSpace(c.DocumentTitle)?Host(t.Url):c.DocumentTitle;UpdateChrome();}};
            c.HistoryChanged+=(_,_)=>{if(t==active)UpdateChrome();};
            c.NavigationCompleted+=(_,e)=>{if(t.View==w){t.Loading=false;if(!e.IsSuccess)status.Text="Page error: "+e.WebErrorStatus;UpdateChrome();}};
            c.NavigationStarting+=(_,_)=>t.Loading=true;
            c.PermissionRequested+=(_,e)=>{e.SavesInProfile=false;if(t!=active){e.State=CoreWebView2PermissionState.Deny;return;}bool ok=MessageBox.Show(this,$"{e.Uri}\nAllow {e.PermissionKind} for this request?","Website permission",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;e.State=ok?CoreWebView2PermissionState.Allow:CoreWebView2PermissionState.Deny;};
            c.NewWindowRequested+=async (_,e)=>{var d=e.GetDeferral();try{e.Handled=true;if(!IsWeb(e.Uri)||closing)return;var n=new Tab{Url=e.Uri,Title=Host(e.Uri),Space=t.Space};tabs.Add(n);if(ProfileFor(n.Url)==t.Profile){await Ensure(n,true);if(n.View?.CoreWebView2!=null){e.NewWindow=n.View.CoreWebView2;}}else await Ensure(n);await Select(n);}catch(Exception ex){MessageBox.Show(ex.Message,"Popup");}finally{d.Complete();}};
            c.DownloadStarting+=(_,e)=>{t.Downloads++;var op=e.DownloadOperation;bool counted=true;void Done(){if(counted&&op.State!=CoreWebView2DownloadState.InProgress){counted=false;t.Downloads=Math.Max(0,t.Downloads-1);}}op.StateChanged+=(_,_)=>Done();Done();};
            c.ProcessFailed+=(_,e)=>{if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited||e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited)BeginInvoke(new Action(()=>{if(t.View==w){DisposeView(t);LayoutViews();UpdateChrome();status.Text="Renderer stopped. Select the tab or reload to retry.";}}));};
            w.KeyDown+=(_,e)=>{if(Shortcut(e.KeyData)){e.Handled=true;e.SuppressKeyPress=true;}};
            if(!popup)c.Navigate(t.Url);
        }catch(Exception e){DisposeView(t);MessageBox.Show(this,"Could not initialize WebView2. Check that the Evergreen runtime is installed.\n"+e.Message,"SHŪNYA");}
    }
    async Task Navigate(string raw){if(active==null||busy||closing)return;string u;try{u=Normalize(raw);}catch(Exception e){MessageBox.Show(e.Message);return;}var t=active;busy=true;try{if(u=="about:blank"){if(!ConfirmReload(t))return;DisposeView(t);t.Url=u;t.Title="New tab";}else if(t.View?.CoreWebView2==null||ProfileFor(u)!=t.Profile){if(t.View!=null&&!ConfirmReload(t))return;DisposeView(t);t.Url=u;t.Title=Host(u);await Ensure(t);}else{Wake(t);t.View.CoreWebView2.Navigate(u);}address.Text=u=="about:blank"?"":u;LayoutViews();UpdateChrome(false);t.View?.Focus();}finally{busy=false;}}
    void Wake(Tab t){if(t.Sleeping||t.Suspending){try{t.View?.CoreWebView2?.Resume();}catch{}t.Sleeping=false;}t.LastUsed=DateTime.UtcNow;}
    async Task SleepIdle(){if(!prefs.AutoSleep||busy||closing)return;foreach(var t in tabs.ToArray()){var w=t.View;var c=w?.CoreWebView2;if(t==active||t==split||t.KeepAwake||t.Sleeping||t.Suspending||t.Loading||t.Downloads>0||c==null||DateTime.UtcNow-t.LastUsed<TimeSpan.FromMinutes(prefs.SleepMinutes))continue;try{if(c.IsDocumentPlayingAudio)continue;t.Suspending=true;bool result=await c.TrySuspendAsync();if(t.View==w){if(t==active||t==split||t.KeepAwake){c.Resume();t.Sleeping=false;}else t.Sleeping=result;}}catch{}finally{t.Suspending=false;}}UpdateChrome(false);}
    bool ConfirmReload(Tab t){if(t.Downloads>0){MessageBox.Show("Finish downloads before unloading this tab.");return false;}return t.View==null||MessageBox.Show(this,"This will reload the page and can lose unsaved work or playback. Continue?","Unload tab",MessageBoxButtons.YesNo)==DialogResult.Yes;}
    void DisposeView(Tab t){var w=t.View;t.View=null;t.Sleeping=false;t.Suspending=false;t.Loading=false;if(w!=null){tabHost.Controls.Remove(w);w.Dispose();}}
    void Discard(Tab t){if(busy||closing||t==active||t==split){MessageBox.Show("Only background tabs can be unloaded.");return;}if(ConfirmReload(t)){DisposeView(t);UpdateChrome();}}
    async Task CloseTab(Tab t){if(busy||closing||!tabs.Contains(t))return;if(t.Downloads>0&&MessageBox.Show("Close tab and cancel its downloads?","Download active",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;bool was=t==active;if(t==split||was)split=null;DisposeView(t);int i=tabs.IndexOf(t);tabs.Remove(t);if(was){active=null;var next=tabs.LastOrDefault(x=>x.Space==t.Space)??tabs.LastOrDefault();if(next==null)await NewTab();else await Select(next);}else{LayoutViews();UpdateChrome();}}
    async Task SplitWith(Tab t){if(active==null||active==t||busy||closing)return;if(active.View==null){MessageBox.Show("Open a website in the current tab first.");return;}if(t.Url=="about:blank"){MessageBox.Show("Open a website in that tab first.");return;}busy=true;try{split=t;await Ensure(t);if(t.View==null)split=null;Wake(t);LayoutViews();UpdateChrome();}finally{busy=false;}}
    void Go(int d){var c=active?.View?.CoreWebView2;if(c==null)return;if(d<0&&c.CanGoBack)c.GoBack();if(d>0&&c.CanGoForward)c.GoForward();}
    async void Reload(){if(active==null||busy)return;if(active.View==null){await Select(active);return;}active.View.CoreWebView2?.Reload();}
    void ToggleCompact(){compact=!compact;LayoutUi();}
    void Fullscreen(){full=!full;if(full){oldWindowState=WindowState;WindowState=FormWindowState.Normal;FormBorderStyle=FormBorderStyle.None;WindowState=FormWindowState.Maximized;}else{WindowState=FormWindowState.Normal;FormBorderStyle=FormBorderStyle.Sizable;WindowState=oldWindowState;}LayoutUi();}
    void Cycle(int d){if(active==null)return;var list=tabs.Where(t=>t.Space==active.Space).ToList();if(list.Count>1)_=Select(list[(list.IndexOf(active)+d+list.Count)%list.Count]);}
    void BookmarkCurrent(){if(active==null||!IsWeb(active.Url))return;var old=prefs.Bookmarks.FirstOrDefault(b=>b.Url==active.Url);if(old!=null)prefs.Bookmarks.Remove(old);else prefs.Bookmarks.Add(new Bookmark{Title=active.Title,Url=active.Url});Save();UpdateChrome();}
    void ShowBookmarks(){var m=new ContextMenuStrip();if(prefs.Bookmarks.Count==0)m.Items.Add("No saved bookmarks").Enabled=false;foreach(var b in prefs.Bookmarks){m.Items.Add(b.Title+" — "+Host(b.Url),null,(_,_)=>_=NewTab(b.Url));}m.Closed+=(_,_)=>m.Dispose();m.Show(sidebar.Visible?sidebar:bar,new Point(10,sidebar.Visible?Math.Max(0,sidebar.Height-150):bar.Height));}
    void NewWorkspace(){var s=Prompt("Workspace name","");if(string.IsNullOrWhiteSpace(s))return;s=s.Trim();if(!spaces.Contains(s))spaces.Add(s);_=NewTab(space:s);}
    void Move(Tab t){var s=Prompt("Move tab to workspace",t.Space);if(string.IsNullOrWhiteSpace(s))return;s=s.Trim();if(!spaces.Contains(s))spaces.Add(s);t.Space=s;UpdateChrome();}
    string? Prompt(string title,string value){using var f=new Form{Text=title,StartPosition=FormStartPosition.CenterParent,Size=new Size(430,150),FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false};var input=new TextBox{Dock=DockStyle.Top,Text=value};var ok=new Button{Dock=DockStyle.Bottom,Text="OK",DialogResult=DialogResult.OK};f.Controls.AddRange(new Control[]{input,ok});f.AcceptButton=ok;return f.ShowDialog(this)==DialogResult.OK?input.Text:null;}
    async void SitePrivacy(){if(active==null||!IsWeb(active.Url)||busy)return;var t=active;string h=Host(t.Url);bool strict=!exceptions.Contains(h);if(MessageBox.Show(this,$"{h}\n{(strict?"Use Balanced tracking prevention for this site until the session ends?":"Restore Strict tracking prevention?")} This may sign you out or reload the page.","Site privacy",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;if(!ConfirmReload(t))return;if(strict)exceptions.Add(h);else exceptions.Remove(h);DisposeView(t);await Select(t);}
    void Settings(){using var f=new Form{Text="SHŪNYA / Settings",Size=new Size(470,330),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog};var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(16)};var vertical=new CheckBox{Text="Vertical tabs",Checked=prefs.Vertical,AutoSize=true};var sleep=new CheckBox{Text="Automatically suspend idle background tabs",Checked=prefs.AutoSleep,AutoSize=true};var n=new NumericUpDown{Minimum=1,Maximum=60,Value=prefs.SleepMinutes,Width=100};var ok=new Button{Text="Save",DialogResult=DialogResult.OK,Width=100};p.Controls.AddRange(new Control[]{vertical,sleep,new Label{Text="Sleep after minutes",AutoSize=true},n,new Label{Text="Session privacy is on. Bookmarks and preferences persist.",AutoSize=true},new Label{Text="Keep important tabs awake from their context menu.",AutoSize=true},ok});f.Controls.Add(p);f.AcceptButton=ok;if(f.ShowDialog(this)==DialogResult.OK){prefs.Vertical=vertical.Checked;prefs.AutoSleep=sleep.Checked;prefs.SleepMinutes=(int)n.Value;if(!prefs.AutoSleep)foreach(var t in tabs)Wake(t);Save();LayoutUi();UpdateChrome();}}
    void ShowMenu(){var m=new ContextMenuStrip();m.Items.Add("New tab",null,(_,_)=>_=NewTab());m.Items.Add("Bookmarks",null,(_,_)=>ShowBookmarks());m.Items.Add("New workspace",null,(_,_)=>NewWorkspace());m.Items.Add("Site tracking prevention",null,(_,_)=>SitePrivacy());m.Items.Add("Keep active tab awake",null,(_,_)=>{if(active!=null){active.KeepAwake=!active.KeepAwake;Wake(active);UpdateChrome();}});m.Items.Add("Stop split view",null,(_,_)=>{split=null;LayoutViews();UpdateChrome();});m.Items.Add("Toggle sidebar",null,(_,_)=>ToggleCompact());m.Items.Add("Settings",null,(_,_)=>Settings());m.Items.Add("About & privacy",null,(_,_)=>Help());m.Closed+=(_,_)=>m.Dispose();m.Show(bar,new Point(Math.Max(0,bar.Width-180),bar.Height));}
    void Help()=>MessageBox.Show(this,"SHŪNYA 0.2 alpha\nSession-based browsing. Websites, network operators, operating system and parental safety controls may still record activity. No app browsing-history database. Bookmarks, downloads and settings persist. Engine cache cleanup is best effort; legacy versions may have saved data. Not anonymous.\n\nCtrl+L address · Ctrl+T new · Ctrl+W close · Ctrl+Tab switch · Ctrl+B sidebar · Ctrl+D bookmark · F11 full screen · F1 help.\nAutomatic sleep is reversible; calls and forms may need Keep awake. RAM and website compatibility have not been benchmarked.","About SHŪNYA");
    bool Shortcut(Keys k){Action? a=k switch{Keys.Control|Keys.L=>()=>{if(full)Fullscreen();address.Focus();address.SelectAll();},Keys.Control|Keys.T=>()=>_=NewTab(),Keys.Control|Keys.W=>()=>{if(active!=null)_=CloseTab(active);},Keys.Control|Keys.Tab=>()=>Cycle(1),Keys.Control|Keys.Shift|Keys.Tab=>()=>Cycle(-1),Keys.Control|Keys.B=>ToggleCompact,Keys.Control|Keys.D=>BookmarkCurrent,Keys.Control|Keys.R=>Reload,Keys.Alt|Keys.Left=>()=>Go(-1),Keys.Alt|Keys.Right=>()=>Go(1),Keys.F11=>Fullscreen,Keys.F1=>Help,_=>null};if(a==null)return false;BeginInvoke(a);return true;}
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)=>Shortcut(keyData)||base.ProcessCmdKey(ref msg,keyData);
    async void CloseRequested(object? sender,FormClosingEventArgs e){if(cleanupComplete)return;e.Cancel=true;if(closing)return;if(tabs.Any(t=>t.Downloads>0)&&MessageBox.Show("Downloads are running. Close anyway?","SHŪNYA",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;closing=true;idle.Stop();Save();
        foreach(var p in tabs.Select(t=>t.View?.CoreWebView2?.Profile).Where(p=>p!=null).GroupBy(p=>p!.ProfileName).Select(g=>g.First()).ToArray()){try{await p!.ClearBrowsingDataAsync();}catch{}}
        foreach(var t in tabs)DisposeView(t);
        try{await Task.Run(()=>{for(int i=0;i<8;i++){try{if(Directory.Exists(sessionDir))Directory.Delete(sessionDir,true);return;}catch{Thread.Sleep(250);}}});}catch{}
        cleanupComplete=true;Close();
    }
}
