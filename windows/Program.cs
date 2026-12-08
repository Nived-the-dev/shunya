using System.Text.Json;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Shunya;
static class Program {
    [STAThread] static void Main(string[] args) {
        if(args.Length==1&&args[0]=="--self-test"){Environment.ExitCode=PasswordTools.SelfTest()?0:1;return;}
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
    public string VerticalEdge {get;set;}="Left";
    public string HorizontalEdge {get;set;}="Top";
    public bool Translucent {get;set;}=true;
    public bool GuideSeen {get;set;}
    public bool BlockPermissions {get;set;}=true;
    public bool IsolateNewTabs {get;set;}=false;
    public bool BlockAds {get;set;}=true;
    public int HideDelay {get;set;}=450;
    public List<Bookmark> Bookmarks {get;set;}=new();
}
sealed class Tab {
    public string Url="about:blank",Title="New tab",Space="General",Profile="Strict";
    public WebView2? View;
    public DateTime LastUsed=DateTime.UtcNow;
    public bool KeepAwake, Sleeping, Suspending, Loading, Pinned;
    public Image? Favicon;
    public bool Isolated;
    public readonly string Identity=Guid.NewGuid().ToString("N");
    public int Blocked;
    public int Downloads;
}
sealed class Browser:Form {
    static readonly Color Bg=Color.FromArgb(16,16,16), Side=Color.FromArgb(22,22,22), Card=Color.FromArgb(41,41,41), TextColor=Color.FromArgb(238,237,231), Muted=Color.FromArgb(157,157,151), Rule=Color.FromArgb(104,104,99);
    readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Shunya");
    readonly string sessionDir;
    readonly List<Tab> tabs=new();
    readonly HashSet<string> exceptions=new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> adExceptions=new(StringComparer.OrdinalIgnoreCase);
    readonly List<string> spaces=new(){"General"};
    readonly Preferences prefs;
    readonly Panel sidebar=new(), bar=new(), page=new(), tabHost=new(), horizontal=new(), captionBar=new(), addressFrame=new(), searchFrame=new();
    readonly Panel start=new();
    EdgePanel? topOverlay,tabOverlay;
    readonly System.Windows.Forms.Timer edgeTimer=new(){Interval=80};
    long topUntil,tabUntil;bool tabLocked,draggingTab;int menuDepth;
    string tabStamp="";
    readonly Label captionText=new(), homeHint=new();
    Button? minButton,maxButton,exitButton,workspaceButton;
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
        Text="SHŪNYA";Font=Typography.Make(10);MinimumSize=new Size(820,540);Size=new Size(1260,820);FormBorderStyle=FormBorderStyle.None;ControlBox=false;DoubleBuffered=true;BackColor=Bg;ForeColor=TextColor;KeyPreview=true;MaximizedBounds=Screen.FromControl(this).WorkingArea;WindowState=FormWindowState.Maximized;
        ToolStripManager.Renderer=new MonoMenuRenderer();
        Directory.CreateDirectory(root);
        sessionDir=Path.Combine(root,"RuntimeSessions",Guid.NewGuid().ToString("N"));
        prefs=Load();
        BuildUi();
        idle.Tick+=async (_,_)=>await SleepIdle();
        Resize+=(_,_)=>LayoutUi();LocationChanged+=(_,_)=>PositionOverlays();
        LocationChanged+=(_,_)=>{if(!full&&WindowState==FormWindowState.Normal)MaximizedBounds=Screen.FromControl(this).WorkingArea;};
        Shown+=async (_,_)=>{idle.Start();await NewTab();edgeTimer.Tick+=(_,_)=>CheckEdges();edgeTimer.Start();if(!prefs.GuideSeen){Help();prefs.GuideSeen=true;Save();}};
        FormClosing+=CloseRequested;
        FormClosed+=(_,_)=>{idle.Dispose();edgeTimer.Dispose();tip.Dispose();};
    }
    Preferences Load(){try{var p=Path.Combine(root,"preferences-v2.json");if(File.Exists(p)){var x=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(p));if(x!=null&&x.Bookmarks!=null){x.Bookmarks=x.Bookmarks.Where(b=>b!=null&&IsWeb(b.Url)).ToList();x.SleepMinutes=Math.Clamp(x.SleepMinutes,1,60);return x;}}}catch{}return new();}
    void Save(){try{string p=Path.Combine(root,"preferences-v2.json");File.WriteAllText(p+".tmp",JsonSerializer.Serialize(prefs,new JsonSerializerOptions{WriteIndented=true}));File.Move(p+".tmp",p,true);}catch(Exception e){status.Text="Preferences could not be saved: "+e.Message;}}
    static bool IsWeb(string? u)=>Uri.TryCreate(u,UriKind.Absolute,out var x)&&(x.Scheme=="https"||x.Scheme=="http")&&!string.IsNullOrEmpty(x.Host)&&string.IsNullOrEmpty(x.UserInfo);
    static string Host(string u)=>Uri.TryCreate(u,UriKind.Absolute,out var x)?x.IdnHost:"";
    static string Normalize(string s){s=s.Trim();if(s.Length==0)return "about:blank";if(IsWeb(s))return s;if(s.Contains("://")||s.StartsWith("javascript:",StringComparison.OrdinalIgnoreCase)||s.StartsWith("file:",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Enter a valid HTTP or HTTPS address.");if(!s.Any(char.IsWhiteSpace)&&s.Contains('.')&&IsWeb("https://"+s))return "https://"+s;return "https://duckduckgo.com/?q="+Uri.EscapeDataString(s);}
    Button MakeButton(string label,string hint,Action action,int width=40){var b=new MonoButton{Text=label,Font=Typography.Make(10),Width=width,Height=32,FlatStyle=FlatStyle.Flat,BackColor=Side,ForeColor=TextColor,Margin=new Padding(2),TabStop=true,Cursor=Cursors.Hand};b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Card;b.Click+=(_,_)=>action();tip.SetToolTip(b,hint);b.AccessibleName=hint;return b;}
    Label Label(string s,int size,Color color)=>new(){Text=s,Font=new Font("Segoe UI",size),ForeColor=color,AutoSize=false};
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd,int msg,IntPtr wParam,IntPtr lParam);
    protected override CreateParams CreateParams { get { var p=base.CreateParams;p.Style|=0x00020000|0x00010000|0x00080000;return p;} }
    void MaxRestore(){if(full){Fullscreen();return;}if(WindowState==FormWindowState.Maximized)WindowState=FormWindowState.Normal;else{MaximizedBounds=Screen.FromControl(this).WorkingArea;WindowState=FormWindowState.Maximized;}}
    void DragCaption(object? sender,MouseEventArgs e){if(e.Button!=MouseButtons.Left||full)return;if(e.Clicks==2){MaxRestore();return;}if(WindowState==FormWindowState.Maximized){var pt=Cursor.Position;double ratio=(double)(pt.X-Left)/Math.Max(1,Width);WindowState=FormWindowState.Normal;Location=new Point(pt.X-(int)(Width*Math.Clamp(ratio,0,1)),pt.Y-16);}ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);}
    protected override void WndProc(ref Message m){base.WndProc(ref m);if(m.Msg==0x84&&(int)m.Result==1&&!full&&WindowState==FormWindowState.Normal){long v=m.LParam.ToInt64();var p=PointToClient(new Point(unchecked((short)(v&0xffff)),unchecked((short)((v>>16)&0xffff))));bool l=p.X<7,r=p.X>=ClientSize.Width-7,t=p.Y<7,b=p.Y>=ClientSize.Height-7;m.Result=(IntPtr)(t&&l?13:t&&r?14:b&&l?16:b&&r?17:l?10:r?11:t?12:b?15:1);}}
    void BuildUi(){
        captionBar.BackColor=Bg;Controls.Add(captionBar);captionText.Text="Ø  /  SHŪNYA";captionText.Font=new Font("Consolas",10,FontStyle.Bold);captionText.ForeColor=TextColor;captionText.TextAlign=ContentAlignment.MiddleLeft;captionBar.Controls.Add(captionText);
        minButton=MakeButton("−","Minimize window",()=>WindowState=FormWindowState.Minimized,42);maxButton=MakeButton("□","Maximize or restore window",MaxRestore,42);exitButton=MakeButton("×","Close window",Close,42);foreach(var b in new[]{minButton,maxButton,exitButton}){b.BackColor=Bg;b.Font=new Font("Segoe UI",13);captionBar.Controls.Add(b);}captionBar.MouseDown+=DragCaption;captionText.MouseDown+=DragCaption;captionBar.Paint+=(_,e)=>{using var pen=new Pen(Rule);e.Graphics.DrawLine(pen,0,captionBar.Height-1,captionBar.Width,captionBar.Height-1);};
        foreach(var p in new[]{sidebar,bar,horizontal}){p.BackColor=Side;Controls.Add(p);}
        page.BackColor=Rule;page.Padding=new Padding(1);Controls.Add(page);page.Controls.Add(tabHost);tabHost.BackColor=Bg;tabHost.Dock=DockStyle.Fill;tabHost.Controls.Add(start);
        start.BackColor=Color.Black;start.Dock=DockStyle.Fill;
        homeTitle.Text="SHŪNYA";homeTitle.Font=new Font("Georgia",54);homeTitle.BackColor=Color.Transparent;homeTitle.ForeColor=TextColor;homeTitle.TextAlign=ContentAlignment.MiddleCenter;start.Controls.Add(homeTitle);
        searchFrame.BackColor=Color.Black;searchFrame.Paint+=(_,e)=>{using var p=new Pen(search.Focused?TextColor:Rule);e.Graphics.DrawLine(p,0,searchFrame.Height-1,searchFrame.Width,searchFrame.Height-1);};search.Enter+=(_,_)=>searchFrame.Invalidate();search.Leave+=(_,_)=>searchFrame.Invalidate();start.Controls.Add(searchFrame);
        search.Font=new Font("Segoe UI",15);search.ForeColor=TextColor;search.BackColor=Color.Black;search.PlaceholderText="Search or enter a URL";search.BorderStyle=BorderStyle.None;search.TextAlign=HorizontalAlignment.Center;searchFrame.Controls.Add(search);
        var gear=MakeButton("","Settings",Settings,44);gear.BackColor=Color.Black;((MonoButton)gear).Gear=true;start.Controls.Add(gear);
        search.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;_=Navigate(search.Text);}};
        start.Resize+=(_,_)=>{int w=Math.Min(480,Math.Max(170,start.Width-80)), y=Math.Max(20,start.Height/2-100);int x=(start.Width-w)/2;homeTitle.SetBounds(x,y,w,100);searchFrame.SetBounds(x,y+126,w,42);search.SetBounds(8,7,w-16,32);gear.SetBounds(Math.Max(0,start.Width-64),Math.Max(0,start.Height-64),44,44);};
        tools.FlowDirection=FlowDirection.LeftToRight;tools.WrapContents=false;tools.BackColor=Side;bar.Controls.Add(tools);
        tools.Controls.Add(MakeButton("☰","Toggle sidebar / compact mode",ToggleCompact));
        back=MakeButton("←","Back (Alt+Left)",()=>Go(-1));forward=MakeButton("→","Forward (Alt+Right)",()=>Go(1));refresh=MakeButton("↻","Reload (Ctrl+R)",Reload);tools.Controls.AddRange(new Control[]{back,forward,refresh});
        addressFrame.BackColor=Bg;addressFrame.Paint+=(_,e)=>{using var p=new Pen(address.Focused?TextColor:Rule);using var shape=MonoButton.Round(new Rectangle(0,0,addressFrame.Width-1,addressFrame.Height-1),16);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;e.Graphics.DrawPath(p,shape);};bar.Controls.Add(addressFrame);address.Font=new Font("Segoe UI",12);address.BackColor=Bg;address.ForeColor=TextColor;address.BorderStyle=BorderStyle.None;address.PlaceholderText="Search or enter a URL";addressFrame.Controls.Add(address);address.Enter+=(_,_)=>addressFrame.Invalidate();address.Leave+=(_,_)=>addressFrame.Invalidate();
        address.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;_=Navigate(address.Text);}};
        var right=new FlowLayoutPanel{FlowDirection=FlowDirection.LeftToRight,WrapContents=false,BackColor=Side,Name="right"};bar.Controls.Add(right);
        star=MakeButton("☆","Save bookmark (Ctrl+D)",BookmarkCurrent);right.Controls.Add(star);right.Controls.Add(MakeButton("＋","New tab (Ctrl+T)",()=>_=NewTab()));right.Controls.Add(MakeButton("⋯","Browser menu",ShowMenu));
        privacyLabel.ForeColor=Muted;privacyLabel.Font=new Font("Segoe UI",9);privacyLabel.TextAlign=ContentAlignment.MiddleLeft;bar.Controls.Add(privacyLabel);
        sideTop.FlowDirection=FlowDirection.TopDown;sideTop.WrapContents=false;sideTop.BackColor=Side;sidebar.Controls.Add(sideTop);
        var brand=Label("01 / WORKSPACES",10,Muted);brand.Font=new Font("Consolas",10);brand.Width=205;brand.Height=30;brand.TextAlign=ContentAlignment.MiddleLeft;sideTop.Controls.Add(brand);
        workspace.DropDownStyle=ComboBoxStyle.DropDownList;workspace.Width=215;workspace.BackColor=Card;workspace.ForeColor=TextColor;workspace.Items.AddRange(spaces.Cast<object>().ToArray());workspace.SelectedIndex=0;
        workspaceButton=MakeButton("General  ▾","Select workspace",WorkspaceMenu,206);workspaceButton.TextAlign=ContentAlignment.MiddleLeft;((MonoButton)workspaceButton).Outline=true;sideTop.Controls.Add(workspaceButton);
        workspace.SelectedIndexChanged+=async (_,_)=>{if(refreshing||busy)return;var s=workspace.SelectedItem?.ToString();if(s==null)return;var t=tabs.FirstOrDefault(x=>x.Space==s);if(t==null)await NewTab(space:s);else await Select(t);};
        var newButton=MakeButton("+  New tab","New tab (Ctrl+T)",()=>_=NewTab(),206);newButton.TextAlign=ContentAlignment.MiddleLeft;((MonoButton)newButton).Outline=true;sideTop.Controls.Add(newButton);
        sidebar.Paint+=(_,e)=>{using var p=new Pen(Rule);e.Graphics.DrawLine(p,sidebar.Width-1,0,sidebar.Width-1,sidebar.Height);};
        rows.FlowDirection=FlowDirection.TopDown;rows.WrapContents=false;rows.AutoScroll=true;sidebar.Controls.Add(rows);
        sideBottom.FlowDirection=FlowDirection.TopDown;sideBottom.WrapContents=false;sidebar.Controls.Add(sideBottom);
        sideBottom.Controls.Add(MakeButton("Bookmarks","Saved bookmarks",ShowBookmarks,206));sideBottom.Controls.Add(MakeButton("New workspace","Create a session workspace",NewWorkspace,206));sideBottom.Controls.Add(MakeButton("Settings","Settings",Settings,206));status.ForeColor=Muted;status.Font=new Font("Segoe UI",9);sidebar.Controls.Add(status);
        horizontalRows.WrapContents=false;horizontalRows.AutoScroll=true;horizontalRows.Dock=DockStyle.Fill;horizontal.Controls.Add(horizontalRows);
        topOverlay=new EdgePanel(Shortcut);tabOverlay=new EdgePanel(Shortcut);
        topOverlay.Controls.Add(captionBar);topOverlay.Controls.Add(bar);tabOverlay.Controls.Add(sidebar);tabOverlay.Controls.Add(horizontal);
        Typography.Apply(this);Typography.Apply(topOverlay);Typography.Apply(tabOverlay);
        LayoutUi();UpdateChrome();
    }
    void LayoutUi(){
        if(topOverlay==null||tabOverlay==null||bar.Controls["right"]==null)return;
        int edge=!full&&WindowState==FormWindowState.Normal?7:0;
        page.SetBounds(edge,edge,Math.Max(1,ClientSize.Width-edge*2),Math.Max(1,ClientSize.Height-edge*2));page.Padding=new Padding(0);page.BackColor=Color.Black;
        sidebar.Visible=prefs.Vertical;horizontal.Visible=!prefs.Vertical;PositionOverlays();LayoutViews();
    }
    void PositionOverlays(){
        if(topOverlay==null||tabOverlay==null||IsDisposed||WindowState==FormWindowState.Minimized)return;
        var p=RectangleToScreen(page.Bounds);int w=Math.Max(1,p.Width),h=Math.Max(1,p.Height);
        int tw=Math.Max(1,w-12);topOverlay.Bounds=new Rectangle(p.Left+6,p.Top+4,tw,102);
        captionBar.SetBounds(0,0,tw,32);captionText.SetBounds(10,0,Math.Max(10,tw-154),30);minButton!.SetBounds(tw-132,0,44,30);maxButton!.SetBounds(tw-88,0,44,30);exitButton!.SetBounds(tw-44,0,44,30);maxButton.Text=WindowState==FormWindowState.Maximized?"❐":"□";
        bar.SetBounds(0,32,tw,70);tools.SetBounds(5,3,176,36);var right=bar.Controls["right"]!;right.SetBounds(Math.Max(185,tw-140),3,138,36);addressFrame.SetBounds(183,5,Math.Max(50,tw-324),36);address.SetBounds(12,6,Math.Max(20,addressFrame.Width-24),28);privacyLabel.SetBounds(185,45,Math.Max(50,tw-190),22);
        if(prefs.Vertical){int sw=232,offset=topOverlay.Visible?110:6,sh=Math.Max(1,h-offset-6);tabOverlay.Bounds=new Rectangle(prefs.VerticalEdge=="Right"?p.Right-sw-6:p.Left+6,p.Top+offset,sw,sh);sidebar.SetBounds(0,0,sw,sh);sideTop.SetBounds(10,9,210,117);rows.SetBounds(10,133,210,Math.Max(30,sh-295));sideBottom.SetBounds(10,Math.Max(170,sh-150),210,110);status.SetBounds(12,Math.Max(195,sh-32),208,31);}
        else{int y=prefs.HorizontalEdge=="Bottom"?p.Bottom-54:p.Top+(topOverlay.Visible?110:6);tabOverlay.Bounds=new Rectangle(p.Left+6,y,tw,48);horizontal.SetBounds(0,0,tw,48);}
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    bool Foreground(){var h=GetForegroundWindow();return h==Handle||GetAncestor(h,3)==Handle||h==topOverlay?.Handle||h==tabOverlay?.Handle;}
    void Reveal(EdgePanel? o){if(o==null||closing||WindowState==FormWindowState.Minimized)return;o.Opacity=prefs.Translucent ? 0.94 : 1.0;if(!o.Visible){o.Show(this);PositionOverlays();}}
    void HideOverlay(EdgePanel? o){if(o?.Visible!=true)return;bool focus=o.ContainsFocus;o.Hide();if(focus){Activate();if(active?.View!=null)active.View.Focus();else search.Focus();}PositionOverlays();}
    void CheckEdges(){
        if(closing||topOverlay==null||tabOverlay==null)return;
        if(menuDepth>0||draggingTab||Application.OpenForms.Cast<Form>().Any(f=>f!=this&&f!=topOverlay&&f!=tabOverlay&&f.Modal))return;
        if(WindowState==FormWindowState.Minimized||!Foreground()){HideOverlay(topOverlay);HideOverlay(tabOverlay);return;}
        var p=RectangleToScreen(page.Bounds);var mouse=Cursor.Position;long now=Environment.TickCount64;int delay=Math.Clamp(prefs.HideDelay,200,1500);
        bool inside=p.Contains(mouse),top=inside&&mouse.Y<p.Top+7;
        bool edge=inside&&(prefs.Vertical?(prefs.VerticalEdge=="Right"?mouse.X>=p.Right-7:mouse.X<p.Left+7):(prefs.HorizontalEdge=="Bottom"?mouse.Y>=p.Bottom-7:mouse.Y<p.Top+7));
        bool overTop=topOverlay.Visible&&topOverlay.Bounds.Contains(mouse),overTab=tabOverlay.Visible&&tabOverlay.Bounds.Contains(mouse);
        if(top||overTop||address.Focused){topUntil=now+delay;if(top)Reveal(topOverlay);}
        else if(now>topUntil)HideOverlay(topOverlay);
        if(edge||overTab||tabLocked){tabUntil=now+delay;if(edge||tabLocked)Reveal(tabOverlay);}
        else if(now>tabUntil)HideOverlay(tabOverlay);
    }
    void FocusAddress(){topUntil=Environment.TickCount64+1500;Reveal(topOverlay);topOverlay?.Activate();address.Focus();address.SelectAll();}
    void TrackMenu(ContextMenuStrip m){m.Opened+=(_,_)=>menuDepth++;m.Closed+=(_,_)=>{menuDepth=Math.Max(0,menuDepth-1);};Typography.Apply(m);}
    void WorkspaceMenu(){var menu=new ContextMenuStrip();TrackMenu(menu);foreach(var space in spaces){var item=menu.Items.Add(space,null,(_,_)=>{workspace.SelectedItem=space;});if(item is ToolStripMenuItem mi)mi.Checked=space==active?.Space;}menu.Items.Add(new ToolStripSeparator());menu.Items.Add("+ New workspace",null,(_,_)=>NewWorkspace());menu.Closed+=(_,_)=>menu.Dispose();menu.Show(workspaceButton!,new Point(0,workspaceButton!.Height));}
    void LayoutViews(){
        foreach(var t in tabs)if(t.View!=null){bool visible=t==active||t==split;t.View.Visible=visible;if(visible){int half=tabHost.Width/2;t.View.SetBounds(t==split?half:0,0,split!=null?(t==split?tabHost.Width-half:half):tabHost.Width,tabHost.Height);t.View.BringToFront();}}
        start.Visible=active?.View==null&&split==null;if(start.Visible)start.BringToFront();
    }
    void RebuildTabs(){
        refreshing=true;
        try{
            var s=active?.Space??workspace.SelectedItem?.ToString()??"General";var stamp=s+"|"+string.Join("|",tabs.Select(t=>t.GetHashCode()+":"+t.Title+":"+t.Url+":"+t.Isolated+":"+t.Pinned+":"+t.KeepAwake+":"+t.Sleeping+":"+(t==active)+":"+t.Space));if(stamp==tabStamp)return;tabStamp=stamp;if(workspace.Items.Count!=spaces.Count){workspace.Items.Clear();workspace.Items.AddRange(spaces.Cast<object>().ToArray());}workspace.SelectedItem=s;if(workspaceButton!=null)workspaceButton.Text=s+"  ▾";
            foreach(var panel in new[]{rows,horizontalRows}){panel.SuspendLayout();while(panel.Controls.Count>0)panel.Controls[0].Dispose();foreach(var t in tabs.Where(x=>x.Space==s).OrderByDescending(x=>x.Pinned)){
                int width=panel==rows?191:188;var item=new Panel{Width=width,Height=36,Margin=new Padding(1,2,1,4),BackColor=t==active?Card:Side,Padding=new Padding(1)};item.Paint+=(_,e)=>{using var pen=new Pen(t==active?TextColor:Rule);e.Graphics.DrawRectangle(pen,0,0,item.Width-1,item.Height-1);};
                var b=MakeButton((t.Isolated?"◈ ":t.Pinned?"◆ ":t.Sleeping?"○ ":"")+t.Title,t.Url,()=>_=Select(t),width-33);((MonoButton)b).TabIcon=t.Favicon;b.BackColor=item.BackColor;b.TextAlign=ContentAlignment.MiddleLeft;b.SetBounds(1,1,width-33,34);
                var close=MakeButton("×","Close tab",()=>_=CloseTab(t),30);close.BackColor=item.BackColor;close.SetBounds(width-31,1,30,34);item.Controls.AddRange(new Control[]{b,close});
                var menu=new ContextMenuStrip();TrackMenu(menu);menu.Items.Add("Open URL in isolated tab",null,(_,_)=>_=NewTab(t.Url,t.Space,true));menu.Items.Add(t.Pinned?"Unpin tab":"Pin tab",null,(_,_)=>{t.Pinned=!t.Pinned;RebuildTabs();});menu.Items.Add(t.KeepAwake?"Allow automatic sleep":"Keep awake",null,(_,_)=>{t.KeepAwake=!t.KeepAwake;if(t.KeepAwake)Wake(t);RebuildTabs();});menu.Items.Add("Unload tab…",null,(_,_)=>Discard(t));menu.Items.Add("Move to workspace…",null,(_,_)=>Move(t));menu.Items.Add("Open beside current",null,async (_,_)=>await SplitWith(t));item.ContextMenuStrip=b.ContextMenuStrip=menu;
                Point origin=Point.Empty;b.MouseDown+=(_,e)=>{origin=e.Location;};b.MouseMove+=(_,e)=>{if(e.Button==MouseButtons.Left&&!draggingTab&&(Math.Abs(e.X-origin.X)>7||Math.Abs(e.Y-origin.Y)>7)){draggingTab=true;try{b.DoDragDrop(t,DragDropEffects.Move);}finally{draggingTab=false;}}};b.AllowDrop=true;b.DragEnter+=(_,e)=>{if(e.Data?.GetDataPresent(typeof(Tab))==true)e.Effect=DragDropEffects.Move;};b.DragDrop+=(_,e)=>{if(e.Data?.GetData(typeof(Tab)) is Tab source&&source!=t&&source.Space==t.Space&&source.Pinned==t.Pinned){int i=tabs.IndexOf(t);tabs.Remove(source);tabs.Insert(Math.Min(i,tabs.Count),source);RebuildTabs();}};item.Disposed+=(_,_)=>menu.Dispose();panel.Controls.Add(item);
            }panel.ResumeLayout();}
        }finally{refreshing=false;}
    }
    void UpdateChrome(bool updateAddress=true){if(IsDisposed||closing)return;var c=active?.View?.CoreWebView2;if(updateAddress&&!address.Focused)address.Text=active?.Url=="about:blank"?"":active?.Url??"";back!.Enabled=c?.CanGoBack==true;forward!.Enabled=c?.CanGoForward==true;refresh!.Enabled=c!=null;privacyLabel.Text=active==null?"SESSION PRIVACY":$"{(active.Isolated?"ISOLATED TAB":"SESSION PRIVACY")}  ·  {(active.Profile=="Strict"?"Strict tracking prevention":"Balanced for this site")}  ·  {(active.Url.StartsWith("https://")?"HTTPS":active.Url.StartsWith("http://")?"HTTP — not encrypted":"New tab")}";star!.Text=prefs.Bookmarks.Any(b=>b.Url==active?.Url)?"★":"☆";status.Text=$"{tabs.Count} tabs  /  {tabs.Count(t=>t.View!=null)} loaded  /  {tabs.Count(t=>t.Sleeping)} sleeping";Text=(active?.Title??"New tab")+" — SHŪNYA";captionText.Text="Ø  /  SHŪNYA    —    "+(active?.Title??"New tab");RebuildTabs();}
    async Task NewTab(string url="about:blank",string? space=null,bool? isolated=null){if(busy||closing)return;var t=new Tab{Url=url,Title=url=="about:blank"?"New tab":Host(url),Space=space??active?.Space??"General",Isolated=isolated??prefs.IsolateNewTabs};tabs.Add(t);await Select(t);if(url=="about:blank"){search.Clear();search.Focus();}}
    async Task Select(Tab t){if(busy||closing||!tabs.Contains(t))return;busy=true;try{if(split==t)split=null;if(active!=null&&active!=t)active.LastUsed=DateTime.UtcNow;active=t;t.LastUsed=DateTime.UtcNow;address.Text=t.Url=="about:blank"?"":t.Url;await Ensure(t);Wake(t);LayoutViews();UpdateChrome(false);if(t.View!=null)t.View.Focus();else search.Focus();}finally{busy=false;}}
    string ProfileFor(string u)=>exceptions.Contains(Host(u))?"Balanced":"Strict";
    async Task Ensure(Tab t, bool popup=false){
        if(t.View!=null||(!popup&&t.Url=="about:blank"))return;
        try{
            env??=await CoreWebView2Environment.CreateAsync(null,sessionDir);
            if(closing||!tabs.Contains(t))return;
            t.Profile=ProfileFor(t.Url);
            var w=new WebView2{Visible=false,DefaultBackgroundColor=Color.White};t.View=w;tabHost.Controls.Add(w);_=w.Handle;
            var o=env.CreateCoreWebView2ControllerOptions();o.ProfileName=t.Isolated?"Tab_"+t.Identity+"_"+t.Profile:t.Profile;o.IsInPrivateModeEnabled=true;
            await w.EnsureCoreWebView2Async(env,o);
            if(closing||t.View!=w)return;
            var c=w.CoreWebView2;c.Profile.PreferredTrackingPreventionLevel=t.Profile=="Strict"?CoreWebView2TrackingPreventionLevel.Strict:CoreWebView2TrackingPreventionLevel.Balanced;
            c.Settings.AreHostObjectsAllowed=false;c.Settings.IsWebMessageEnabled=false;c.Settings.IsPasswordAutosaveEnabled=false;c.Settings.IsGeneralAutofillEnabled=false;c.Settings.AreBrowserAcceleratorKeysEnabled=false;
            foreach(var domain in AdShield.Domains){c.AddWebResourceRequestedFilter("https://"+domain+"/*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);c.AddWebResourceRequestedFilter("https://*."+domain+"/*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);c.AddWebResourceRequestedFilter("http://"+domain+"/*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);c.AddWebResourceRequestedFilter("http://*."+domain+"/*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);}
            c.WebResourceRequested+=(_,e)=>{if(!prefs.BlockAds||adExceptions.Contains(Host(t.Url))||e.ResourceContext==CoreWebView2WebResourceContext.Document)return;try{if(AdShield.Matches(Host(e.Request.Uri))){e.Response=env!.CreateWebResourceResponse(new MemoryStream(Array.Empty<byte>()),204,"No Content","Cache-Control: no-store");t.Blocked++;}}catch{}};
            c.FaviconChanged+=async (_,_)=>{try{using var stream=await c.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);using var img=Image.FromStream(stream);if(t.View!=w)return;var icon=new Bitmap(img,16,16);t.Favicon?.Dispose();t.Favicon=icon;tabStamp="";RebuildTabs();}catch{}};
            c.NavigationStarting+=(_,e)=>{if(!IsWeb(e.Uri)&&e.Uri!="about:blank"){e.Cancel=true;return;}if(IsWeb(e.Uri)&&ProfileFor(e.Uri)!=t.Profile){e.Cancel=true;var u=e.Uri;BeginInvoke(new Action(async()=>{if(t.View!=w||closing)return;if(t.Downloads>0){MessageBox.Show("Finish this tab's downloads before changing its privacy profile.");return;}if(!ConfirmReload(t))return;DisposeView(t);t.Url=u;await Ensure(t);LayoutViews();UpdateChrome();}));}};
            c.SourceChanged+=(_,_)=>{if(t.View==w){t.Url=c.Source;if(t==active&&!address.Focused)address.Text=t.Url=="about:blank"?"":t.Url;UpdateChrome(false);}};
            c.DocumentTitleChanged+=(_,_)=>{if(t.View==w){t.Title=string.IsNullOrWhiteSpace(c.DocumentTitle)?Host(t.Url):c.DocumentTitle;UpdateChrome();}};
            c.HistoryChanged+=(_,_)=>{if(t==active)UpdateChrome();};
            c.NavigationCompleted+=(_,e)=>{if(t.View==w){t.Loading=false;if(!e.IsSuccess)status.Text="Page error: "+e.WebErrorStatus;UpdateChrome();}};
            c.NavigationStarting+=(_,_)=>t.Loading=true;
            c.PermissionRequested+=(_,e)=>{e.SavesInProfile=false;if(prefs.BlockPermissions||t!=active){e.State=CoreWebView2PermissionState.Deny;return;}bool ok=MessageBox.Show(this,$"{e.Uri}\nAllow {e.PermissionKind} for this request?","Website permission",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;e.State=ok?CoreWebView2PermissionState.Allow:CoreWebView2PermissionState.Deny;};
            c.NewWindowRequested+=async (_,e)=>{var d=e.GetDeferral();try{e.Handled=true;if(!IsWeb(e.Uri)||closing)return;var n=new Tab{Url=e.Uri,Title=Host(e.Uri),Space=t.Space,Isolated=t.Isolated||prefs.IsolateNewTabs};tabs.Add(n);if(!n.Isolated&&!t.Isolated&&ProfileFor(n.Url)==t.Profile){await Ensure(n,true);if(n.View?.CoreWebView2!=null){e.NewWindow=n.View.CoreWebView2;}}else await Ensure(n);await Select(n);}catch(Exception ex){MessageBox.Show(ex.Message,"Popup");}finally{d.Complete();}};
            c.DownloadStarting+=(_,e)=>{t.Downloads++;var op=e.DownloadOperation;bool counted=true;void Done(){if(counted&&op.State!=CoreWebView2DownloadState.InProgress){counted=false;t.Downloads=Math.Max(0,t.Downloads-1);}}op.StateChanged+=(_,_)=>Done();Done();};
            c.ProcessFailed+=(_,e)=>{if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited||e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited)BeginInvoke(new Action(()=>{if(t.View==w){DisposeView(t);LayoutViews();UpdateChrome();status.Text="Renderer stopped. Select the tab or reload to retry.";}}));};
            w.KeyDown+=(_,e)=>{if(Shortcut(e.KeyData)){e.Handled=true;e.SuppressKeyPress=true;}};
            if(!popup)c.Navigate(t.Url);
        }catch(Exception e){DisposeView(t);MessageBox.Show(this,"Could not initialize WebView2. Check that the Evergreen runtime is installed.\n"+e.Message,"SHŪNYA");}
    }
    async Task Navigate(string raw){if(active==null||busy||closing)return;string u;try{u=Normalize(raw);}catch(Exception e){MessageBox.Show(e.Message);return;}var t=active;busy=true;try{if(u=="about:blank"){if(!ConfirmReload(t))return;DisposeView(t);t.Url=u;t.Title="New tab";}else if(t.View?.CoreWebView2==null||ProfileFor(u)!=t.Profile){if(t.View!=null&&!ConfirmReload(t))return;DisposeView(t);t.Url=u;t.Title=Host(u);await Ensure(t);}else{Wake(t);t.View.CoreWebView2.Navigate(u);}HideOverlay(topOverlay);address.Text=u=="about:blank"?"":u;LayoutViews();UpdateChrome(false);t.View?.Focus();}finally{busy=false;}}
    void Wake(Tab t){if(t.Sleeping||t.Suspending){try{t.View?.CoreWebView2?.Resume();}catch{}t.Sleeping=false;}t.LastUsed=DateTime.UtcNow;}
    async Task SleepIdle(){if(!prefs.AutoSleep||busy||closing)return;foreach(var t in tabs.ToArray()){var w=t.View;var c=w?.CoreWebView2;if(t==active||t==split||t.Pinned||t.KeepAwake||t.Sleeping||t.Suspending||t.Loading||t.Downloads>0||c==null||DateTime.UtcNow-t.LastUsed<TimeSpan.FromMinutes(prefs.SleepMinutes))continue;try{if(c.IsDocumentPlayingAudio)continue;t.Suspending=true;bool result=await c.TrySuspendAsync();if(t.View==w){if(t==active||t==split||t.Pinned||t.KeepAwake){c.Resume();t.Sleeping=false;}else t.Sleeping=result;}}catch{}finally{t.Suspending=false;}}UpdateChrome(false);}
    bool ConfirmReload(Tab t){if(t.Downloads>0){MessageBox.Show("Finish downloads before unloading this tab.");return false;}return t.View==null||MessageBox.Show(this,"This will reload the page and can lose unsaved work or playback. Continue?","Unload tab",MessageBoxButtons.YesNo)==DialogResult.Yes;}
    void DisposeView(Tab t){var w=t.View;t.View=null;t.Sleeping=false;t.Suspending=false;t.Loading=false;if(w!=null){tabHost.Controls.Remove(w);w.Dispose();}}
    void Discard(Tab t){if(busy||closing||t==active||t==split){MessageBox.Show("Only background tabs can be unloaded.");return;}if(ConfirmReload(t)){DisposeView(t);UpdateChrome();}}
    async Task CloseTab(Tab t){if(busy||closing||!tabs.Contains(t))return;if(t.Downloads>0&&MessageBox.Show("Close tab and cancel its downloads?","Download active",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;bool was=t==active;if(t==split||was)split=null;DisposeView(t);int i=tabs.IndexOf(t);tabs.Remove(t);t.Favicon?.Dispose();if(was){active=null;var next=tabs.LastOrDefault(x=>x.Space==t.Space)??tabs.LastOrDefault();if(next==null)await NewTab();else await Select(next);}else{LayoutViews();UpdateChrome();}}
    async Task SplitWith(Tab t){if(active==null||active==t||busy||closing)return;if(active.View==null){MessageBox.Show("Open a website in the current tab first.");return;}if(t.Url=="about:blank"){MessageBox.Show("Open a website in that tab first.");return;}busy=true;try{split=t;await Ensure(t);if(t.View==null)split=null;Wake(t);LayoutViews();UpdateChrome();}finally{busy=false;}}
    void Go(int d){var c=active?.View?.CoreWebView2;if(c==null)return;if(d<0&&c.CanGoBack)c.GoBack();if(d>0&&c.CanGoForward)c.GoForward();}
    async void Reload(){if(active==null||busy)return;if(active.View==null){await Select(active);return;}active.View.CoreWebView2?.Reload();}
    void ToggleCompact(){tabLocked=!tabLocked;if(tabLocked){Reveal(tabOverlay);tabUntil=Environment.TickCount64+1500;}else HideOverlay(tabOverlay);}
    void Fullscreen(){HideOverlay(topOverlay);HideOverlay(tabOverlay);full=!full;if(full){oldWindowState=WindowState;WindowState=FormWindowState.Normal;MaximizedBounds=Screen.FromControl(this).Bounds;WindowState=FormWindowState.Maximized;}else{WindowState=FormWindowState.Normal;MaximizedBounds=Screen.FromControl(this).WorkingArea;WindowState=oldWindowState;}LayoutUi();}
    void Cycle(int d){if(active==null)return;var list=tabs.Where(t=>t.Space==active.Space).ToList();if(list.Count>1)_=Select(list[(list.IndexOf(active)+d+list.Count)%list.Count]);}
    void BookmarkCurrent(){if(active==null||!IsWeb(active.Url))return;var old=prefs.Bookmarks.FirstOrDefault(b=>b.Url==active.Url);if(old!=null)prefs.Bookmarks.Remove(old);else prefs.Bookmarks.Add(new Bookmark{Title=active.Title,Url=active.Url});Save();UpdateChrome();}
    void ShowBookmarks(){var m=new ContextMenuStrip();TrackMenu(m);if(prefs.Bookmarks.Count==0)m.Items.Add("No saved bookmarks").Enabled=false;foreach(var b in prefs.Bookmarks){m.Items.Add(b.Title+" — "+Host(b.Url),null,(_,_)=>_=NewTab(b.Url));}m.Closed+=(_,_)=>m.Dispose();if(tabOverlay?.Visible==true&&prefs.Vertical)m.Show(sidebar,new Point(10,Math.Max(0,sidebar.Height-150)));else{Reveal(topOverlay);m.Show(bar,new Point(10,bar.Height));}}
    void NewWorkspace(){var s=Prompt("Workspace name","");if(string.IsNullOrWhiteSpace(s))return;s=s.Trim();if(!spaces.Contains(s))spaces.Add(s);_=NewTab(space:s);}
    void Move(Tab t){var s=Prompt("Move tab to workspace",t.Space);if(string.IsNullOrWhiteSpace(s))return;s=s.Trim();if(!spaces.Contains(s))spaces.Add(s);t.Space=s;UpdateChrome();}
    string? Prompt(string title,string value){using var f=new Form{Text=title,StartPosition=FormStartPosition.CenterParent,Size=new Size(430,150),FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false};var input=new TextBox{Dock=DockStyle.Top,Text=value};var ok=new Button{Dock=DockStyle.Bottom,Text="OK",DialogResult=DialogResult.OK};f.Controls.AddRange(new Control[]{input,ok});f.AcceptButton=ok;return f.ShowDialog(this)==DialogResult.OK?input.Text:null;}
    async void SitePrivacy(){if(active==null||!IsWeb(active.Url)||busy)return;var t=active;string h=Host(t.Url);bool strict=!exceptions.Contains(h);if(MessageBox.Show(this,$"{h}\n{(strict?"Use Balanced tracking prevention for this site until the session ends?":"Restore Strict tracking prevention?")} This may sign you out or reload the page.","Site privacy",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;if(!ConfirmReload(t))return;if(strict)exceptions.Add(h);else exceptions.Remove(h);DisposeView(t);await Select(t);}
    void Settings(){
        HideOverlay(topOverlay);HideOverlay(tabOverlay);
        using var f=new Form{Text="SHŪNYA / Settings",ClientSize=new Size(680,650),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.None,BackColor=Bg,ForeColor=TextColor,ShowInTaskbar=false,AutoScaleMode=AutoScaleMode.None};
        var head=new Panel{Dock=DockStyle.Top,Height=58,BackColor=Bg};f.Controls.Add(head);
        var title=new Label{Text="SETTINGS  /  0.6",Font=Typography.Make(15),ForeColor=TextColor,Location=new Point(24,16),Size=new Size(440,35)};head.Controls.Add(title);
        var x=MakeButton("×","Close settings",()=>{f.DialogResult=DialogResult.Cancel;f.Close();},40);x.SetBounds(620,12,38,32);head.Controls.Add(x);head.MouseDown+=(_,e)=>{if(e.Button==MouseButtons.Left){ReleaseCapture();SendMessage(f.Handle,0xA1,(IntPtr)2,IntPtr.Zero);}};
        var footer=new Panel{Dock=DockStyle.Bottom,Height=66,BackColor=Bg};f.Controls.Add(footer);
        var ok=MakeButton("SAVE CHANGES","Save settings",()=>{f.DialogResult=DialogResult.OK;f.Close();},180);((MonoButton)ok).Pill=true;ok.BackColor=TextColor;ok.ForeColor=Bg;ok.SetBounds(476,14,180,38);footer.Controls.Add(ok);
        var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(22,8,22,8),AutoScroll=true,BackColor=Bg};f.Controls.Add(p);p.BringToFront();
        void Section(string name){var label=new Label{Text=name,Font=Typography.Make(10),ForeColor=Muted,Size=new Size(610,27),Margin=new Padding(0,12,0,2)};p.Controls.Add(label);}
        Panel Row(string label){var panel=new Panel{Width=610,Height=42,Margin=new Padding(0,1,0,3),BackColor=Side};var text=new Label{Text=label,Font=Typography.Make(10),ForeColor=TextColor,Location=new Point(12,0),Size=new Size(350,42),TextAlign=ContentAlignment.MiddleLeft};panel.Controls.Add(text);p.Controls.Add(panel);return panel;}
        Func<bool> Toggle(string label,bool value){var row=Row(label);bool state=value;var b=MakeButton(state?"ON":"OFF",label,()=>{},100);((MonoButton)b).Pill=true;void PaintState(){b.Text=state?"ON":"OFF";b.BackColor=state?TextColor:Card;b.ForeColor=state?Bg:TextColor;b.Invalidate();}b.Click+=(_,_)=>{state=!state;PaintState();};b.SetBounds(496,6,100,30);row.Controls.Add(b);PaintState();return ()=>state;}
        Func<string> Choice(string label,string value,string[] choices){var row=Row(label);int i=Array.IndexOf(choices,value);if(i<0)i=0;var b=MakeButton(choices[i]+"  ›",label,()=>{},150);((MonoButton)b).Pill=true;b.Click+=(_,_)=>{i=(i+1)%choices.Length;b.Text=choices[i]+"  ›";};b.SetBounds(446,6,150,30);row.Controls.Add(b);return ()=>choices[i];}
        Func<int> Number(string label,int value,int min,int max,int step){var row=Row(label);int n=Math.Clamp(value,min,max);var display=new Label{Text=n.ToString(),Font=Typography.Make(10),TextAlign=ContentAlignment.MiddleCenter,ForeColor=TextColor};display.SetBounds(490,6,65,30);var minus=MakeButton("−",label+" decrease",()=>{n=Math.Max(min,n-step);display.Text=n.ToString();},38);var plus=MakeButton("+",label+" increase",()=>{n=Math.Min(max,n+step);display.Text=n.ToString();},38);((MonoButton)minus).Pill=true;((MonoButton)plus).Pill=true;minus.SetBounds(448,6,38,30);plus.SetBounds(558,6,38,30);row.Controls.AddRange(new Control[]{minus,display,plus});return ()=>n;}
        Section("01  /  INTERFACE");
        var orientation=Choice("Tab orientation",prefs.Vertical?"Vertical":"Horizontal",new[]{"Vertical","Horizontal"});var ve=Choice("Vertical reveal edge",prefs.VerticalEdge,new[]{"Left","Right"});var he=Choice("Horizontal reveal edge",prefs.HorizontalEdge,new[]{"Top","Bottom"});var glass=Toggle("Translucent overlays",prefs.Translucent);var delay=Number("Hide delay (ms)",prefs.HideDelay,200,1500,50);
        Section("02  /  PRIVACY");
        var isolate=Toggle("New tabs use isolated sessions",prefs.IsolateNewTabs);var ads=Toggle("Built-in ad / tracker blocker",prefs.BlockAds);var permissions=Toggle("Deny website permission requests",prefs.BlockPermissions);
        Section("03  /  PASSWORD SECURITY");
        var passwordTools=MakeButton("PASSWORD TOOLS  ›","Open local password tools",()=>PasswordPanel.Open(f),300);((MonoButton)passwordTools).Pill=true;p.Controls.Add(passwordTools);
        Section("04  /  PERFORMANCE");
        var sleep=Toggle("Suspend idle background tabs",prefs.AutoSleep);var minutes=Number("Sleep delay (minutes)",prefs.SleepMinutes,1,60,1);
        f.CancelButton=x;
        f.Paint+=(_,e)=>{using var pen=new Pen(Rule);e.Graphics.DrawRectangle(pen,0,0,f.ClientSize.Width-1,f.ClientSize.Height-1);};
        if(f.ShowDialog(this)==DialogResult.OK){prefs.Vertical=orientation()=="Vertical";prefs.VerticalEdge=ve();prefs.HorizontalEdge=he();prefs.Translucent=glass();prefs.AutoSleep=sleep();prefs.SleepMinutes=minutes();prefs.BlockPermissions=permissions();prefs.HideDelay=delay();prefs.IsolateNewTabs=isolate();prefs.BlockAds=ads();if(!prefs.AutoSleep)foreach(var t in tabs)Wake(t);Save();LayoutUi();UpdateChrome();}
    }
    void ShowMenu(){var m=new ContextMenuStrip();TrackMenu(m);m.Items.Add("New tab",null,(_,_)=>_=NewTab());m.Items.Add("New isolated tab",null,(_,_)=>_=NewTab(isolated:true));m.Items.Add("Privacy report",null,(_,_)=>PrivacyReport());m.Items.Add("Password tools",null,(_,_)=>OpenPasswordTools());m.Items.Add("Toggle ad blocker for this site",null,(_,_)=>ToggleSiteAds());m.Items.Add("Workspace",null,(_,_)=>{var pick=new ContextMenuStrip();TrackMenu(pick);foreach(var space in spaces){pick.Items.Add(space,null,async (_,_)=>{var t=tabs.FirstOrDefault(x=>x.Space==space);if(t==null)await NewTab(space:space);else await Select(t);});}pick.Closed+=(_,_)=>pick.Dispose();pick.Show(bar,new Point(10,bar.Height));});m.Items.Add("Bookmarks",null,(_,_)=>ShowBookmarks());m.Items.Add("New workspace",null,(_,_)=>NewWorkspace());m.Items.Add("Site tracking prevention",null,(_,_)=>SitePrivacy());m.Items.Add("Keep active tab awake",null,(_,_)=>{if(active!=null){active.KeepAwake=!active.KeepAwake;Wake(active);UpdateChrome();}});m.Items.Add("Stop split view",null,(_,_)=>{split=null;LayoutViews();UpdateChrome();});m.Items.Add("Toggle sidebar",null,(_,_)=>ToggleCompact());m.Items.Add("Switch tab orientation",null,(_,_)=>{prefs.Vertical=!prefs.Vertical;Save();LayoutUi();});m.Items.Add("Settings",null,(_,_)=>Settings());m.Items.Add("About & privacy",null,(_,_)=>Help());m.Closed+=(_,_)=>m.Dispose();m.Show(bar,new Point(Math.Max(0,bar.Width-180),bar.Height));}
    void OpenPasswordTools(){HideOverlay(topOverlay);HideOverlay(tabOverlay);PasswordPanel.Open(this);}
    void PrivacyReport(){var t=active;MessageBox.Show(this,t==null?"No active tab.":$"Tab mode: {(t.Isolated?"Isolated":"Shared session")}\nTracking prevention: {t.Profile}\nAd blocker: {(prefs.BlockAds&&!adExceptions.Contains(Host(t.Url))?"On":"Off")}\nRequests blocked by SHŪNYA: {t.Blocked}\nWebsite permissions: {(prefs.BlockPermissions?"Denied by default":"Ask each time")}\n\nCounts reflect this browser’s starter filter only. Network, OS and device safety controls remain in effect.","SHŪNYA / Privacy");}
    void ToggleSiteAds(){if(active==null||!IsWeb(active.Url))return;string h=Host(active.Url);if(adExceptions.Contains(h))adExceptions.Remove(h);else adExceptions.Add(h);UpdateChrome();Reload();}
    void Help()=>ShowGuide("SHŪNYA 0.6 alpha\nSession-based browsing. Websites, network operators, operating system and parental safety controls may still record activity. No app browsing-history database. Bookmarks, downloads and settings persist. Engine cache cleanup is best effort; legacy versions may have saved data. Not anonymous.\n\nHover at the configured tab edge for tabs; hover at the top for navigation and window controls.\n\nCtrl+L address · Ctrl+T new · Ctrl+Shift+T isolated tab · Ctrl+W close · Ctrl+Tab next · Ctrl+Shift+Tab previous · Ctrl+B lock/unlock tab panel · Ctrl+D bookmark · Ctrl+Shift+P password tools · Ctrl+R reload · Alt+Left back · Alt+Right forward · Esc hide overlays · F11 full screen · F1 help.\nAutomatic sleep is reversible; calls and forms may need Keep awake. RAM and website compatibility have not been benchmarked.");
    void ShowGuide(string content){using var f=new Form{Text="SHŪNYA / Shortcut guide",Size=new Size(660,550),StartPosition=FormStartPosition.CenterParent,BackColor=Color.Black,ForeColor=TextColor,FormBorderStyle=FormBorderStyle.FixedDialog};var text=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,BackColor=Color.Black,ForeColor=TextColor,BorderStyle=BorderStyle.None,Text=content};var ok=new Button{Text="Continue",Height=42,Dock=DockStyle.Bottom,DialogResult=DialogResult.OK};f.Controls.Add(text);f.Controls.Add(ok);f.AcceptButton=ok;Typography.Apply(f);f.ShowDialog(this);}
    bool Shortcut(Keys k){Action? a=k switch{Keys.Control|Keys.L=>FocusAddress,Keys.Control|Keys.T=>()=>_=NewTab(),Keys.Control|Keys.Shift|Keys.T=>()=>_=NewTab(isolated:true),Keys.Control|Keys.W=>()=>{if(active!=null)_=CloseTab(active);},Keys.Control|Keys.Tab=>()=>Cycle(1),Keys.Control|Keys.Shift|Keys.Tab=>()=>Cycle(-1),Keys.Control|Keys.B=>ToggleCompact,Keys.Control|Keys.D=>BookmarkCurrent,Keys.Control|Keys.Shift|Keys.P=>OpenPasswordTools,Keys.Control|Keys.R=>Reload,Keys.Alt|Keys.Left=>()=>Go(-1),Keys.Alt|Keys.Right=>()=>Go(1),Keys.Escape=>()=>{tabLocked=false;HideOverlay(topOverlay);HideOverlay(tabOverlay);},Keys.F11=>Fullscreen,Keys.F1=>Help,_=>null};if(a==null)return false;BeginInvoke(a);return true;}
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)=>Shortcut(keyData)||base.ProcessCmdKey(ref msg,keyData);
    async void CloseRequested(object? sender,FormClosingEventArgs e){if(cleanupComplete)return;e.Cancel=true;if(closing)return;if(tabs.Any(t=>t.Downloads>0)&&MessageBox.Show("Downloads are running. Close anyway?","SHŪNYA",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;closing=true;idle.Stop();edgeTimer.Stop();topOverlay?.Hide();tabOverlay?.Hide();Save();
        foreach(var p in tabs.Select(t=>t.View?.CoreWebView2?.Profile).Where(p=>p!=null).GroupBy(p=>p!.ProfileName).Select(g=>g.First()).ToArray()){try{await p!.ClearBrowsingDataAsync();}catch{}}
        foreach(var t in tabs){DisposeView(t);t.Favicon?.Dispose();}
        try{await Task.Run(()=>{for(int i=0;i<8;i++){try{if(Directory.Exists(sessionDir))Directory.Delete(sessionDir,true);return;}catch{Thread.Sleep(250);}}});}catch{}
        cleanupComplete=true;Close();
    }
}

sealed class MonoButton:Button {
    bool hover,down;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Outline {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Image? TabIcon {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public bool Pill {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public bool Gear {get;set;}
    public MonoButton(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;down=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
    public static GraphicsPath Round(Rectangle b,int radius){var p=new GraphicsPath();int d=Math.Max(1,Math.Min(radius*2,Math.Min(b.Width,b.Height)));p.AddArc(b.Left,b.Top,d,d,180,90);p.AddArc(b.Right-d,b.Top,d,d,270,90);p.AddArc(b.Right-d,b.Bottom-d,d,d,0,90);p.AddArc(b.Left,b.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        Color paint=!Enabled?BackColor:down?Color.FromArgb(100,100,100):hover?(BackColor.GetBrightness()>.6?Color.FromArgb(190,190,185):Color.FromArgb(49,49,49)):BackColor;
        if(Pill){g.Clear(Parent?.BackColor??BackColor);using var path=Round(new Rectangle(1,1,Math.Max(2,Width-3),Math.Max(2,Height-3)),Height/2);using var fill=new SolidBrush(paint);using var line=new Pen(Color.FromArgb(130,130,125));g.FillPath(fill,path);g.DrawPath(line,path);}else g.Clear(paint);
        if(Gear){float cx=Width/2f,cy=Height/2f;using var pen=new Pen(ForeColor,1.6f);using var path=new GraphicsPath();var pts=new List<PointF>();for(int i=0;i<32;i++){double a=i*Math.PI/16;float radius=i%4==0||i%4==3?10:13;pts.Add(new PointF(cx+(float)Math.Cos(a)*radius,cy+(float)Math.Sin(a)*radius));}path.AddPolygon(pts.ToArray());g.DrawPath(pen,path);g.DrawEllipse(pen,cx-4,cy-4,8,8);return;}
        if(!Pill&&(Outline||Focused)){using var p=new Pen(Focused?Color.FromArgb(215,215,209):Color.FromArgb(114,114,109));g.DrawRectangle(p,0,0,Math.Max(0,Width-1),Math.Max(0,Height-1));}
        var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
        flags|=TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter;
        var b=TextAlign==ContentAlignment.MiddleLeft?new Rectangle(8,0,Math.Max(1,Width-14),Height):ClientRectangle;
        if(TabIcon!=null){g.DrawImage(TabIcon,8,(Height-16)/2,16,16);b.X+=20;b.Width=Math.Max(1,b.Width-20);}
        TextRenderer.DrawText(g,Text,Font,b,Enabled?ForeColor:Color.FromArgb(121,121,117),flags);
    }
}
sealed class MonoMenuColors:ProfessionalColorTable {
    static Color dark=Color.FromArgb(24,24,24), selected=Color.FromArgb(55,55,55), line=Color.FromArgb(120,120,116);
    public override Color ToolStripDropDownBackground=>dark;
    public override Color ImageMarginGradientBegin=>dark;
    public override Color ImageMarginGradientMiddle=>dark;
    public override Color ImageMarginGradientEnd=>dark;
    public override Color MenuItemSelected=>selected;
    public override Color MenuItemSelectedGradientBegin=>selected;
    public override Color MenuItemSelectedGradientEnd=>selected;
    public override Color MenuItemBorder=>line;
    public override Color MenuBorder=>line;
    public override Color SeparatorDark=>line;
    public override Color SeparatorLight=>dark;
    public override Color CheckBackground=>selected;
    public override Color CheckSelectedBackground=>selected;
}
sealed class MonoMenuRenderer:ToolStripProfessionalRenderer {
    public MonoMenuRenderer():base(new MonoMenuColors()){RoundedEdges=false;}
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){e.TextColor=e.Item.Enabled?Color.FromArgb(235,234,228):Color.FromArgb(125,125,120);base.OnRenderItemText(e);}
}

static class Typography{
    static readonly string family=Resolve();
    static string Resolve(){using var fonts=new System.Drawing.Text.InstalledFontCollection();var names=fonts.Families.Select(x=>x.Name).ToArray();return names.FirstOrDefault(x=>x.Equals("Inky Mono",StringComparison.OrdinalIgnoreCase))??names.FirstOrDefault(x=>x.StartsWith("Inky Mono",StringComparison.OrdinalIgnoreCase))??names.FirstOrDefault(x=>x.Equals("Cascadia Mono",StringComparison.OrdinalIgnoreCase))??"Consolas";}
    public static Font Make(float size,FontStyle style=FontStyle.Regular){try{return new Font(family,size,style);}catch{return new Font(family,size);}}
    public static void Apply(Control c){if(c is WebView2)return;if(!c.Font.Name.Contains("Symbol",StringComparison.OrdinalIgnoreCase))c.Font=Make(c.Font.Size,c.Font.Style);foreach(Control child in c.Controls)Apply(child);if(c is ToolStrip strip)foreach(ToolStripItem item in strip.Items)item.Font=Make(10);}
}
sealed class EdgePanel:Form{
    readonly Func<Keys,bool> shortcut;
    public EdgePanel(Func<Keys,bool> keys){shortcut=keys;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;BackColor=Color.FromArgb(22,22,22);DoubleBuffered=true;KeyPreview=true;}
    protected override bool ShowWithoutActivation=>true;
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)=>shortcut(keyData)||base.ProcessCmdKey(ref msg,keyData);
}

static class AdShield {
    // Small, independently authored starter list; no downloaded or remotely executed rules.
    public static readonly string[] Domains={"doubleclick.net","googlesyndication.com","googleadservices.com","adnxs.com","rubiconproject.com","pubmatic.com","openx.net","criteo.com","criteo.net","adform.net","advertising.com","adsrvr.org","smartadserver.com","taboola.com","outbrain.com","scorecardresearch.com","quantserve.com"};
    static readonly HashSet<string> Set=new(Domains,StringComparer.OrdinalIgnoreCase);
    public static bool Matches(string host){while(host.Length>0){if(Set.Contains(host))return true;int i=host.IndexOf('.');if(i<0)break;host=host[(i+1)..];}return false;}
}

static class PasswordTools {
    const string Lower="abcdefghijklmnopqrstuvwxyz",Upper="ABCDEFGHIJKLMNOPQRSTUVWXYZ",Digits="0123456789",Symbols="!@#$%^&*()-_=+[]{}:,.?";
    public static string Generate(int length,bool symbols){
        if(length<16||length>64)throw new ArgumentOutOfRangeException(nameof(length));
        string alphabet=Lower+Upper+Digits+(symbols?Symbols:"");
        var chars=new char[length];
        try{
            // Rejection sampling preserves a uniform distribution over strings meeting the selected policy.
            do{for(int i=0;i<chars.Length;i++)chars[i]=alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(alphabet.Length)];}
            while(!chars.Any(Lower.Contains)||!chars.Any(Upper.Contains)||!chars.Any(Digits.Contains)||(symbols&&!chars.Any(Symbols.Contains)));
            return new string(chars);
        }finally{Array.Clear(chars);}
    }
    public static string Assess(string value){
        if(value.Length==0)return "Enter a password to check locally.";
        if(value.Length<12)return "Too short. Use at least 16 random characters.";
        if(value.Distinct().Count()<5||Enumerable.Range(1,Math.Min(8,value.Length/2)).Any(p=>Enumerable.Range(p,value.Length-p).All(i=>value[i]==value[i%p])))return "Repetitive pattern. Generate a unique password.";
        string[] common={"password","qwerty","123456","letmein","admin","iloveyou","welcome","abcdef"};
        if(common.Any(x=>value.Contains(x,StringComparison.OrdinalIgnoreCase)))return "Contains a common pattern. Generate a unique password.";
        if(value.Length<16)return "Consider a longer, randomly generated password.";
        return "Length is good. Strength still depends on randomness and uniqueness. No breach check performed.";
    }
    public static bool SelfTest(){
        try{
            foreach(int length in new[]{16,24,64})foreach(bool symbols in new[]{false,true}){
                var sample=new HashSet<string>();
                for(int i=0;i<24;i++){
                    string v=Generate(length,symbols);
                    if(v.Length!=length||!v.Any(Lower.Contains)||!v.Any(Upper.Contains)||!v.Any(Digits.Contains)||v.Any(c=>!(Lower+Upper+Digits+(symbols?Symbols:"")).Contains(c))||(symbols&&!v.Any(Symbols.Contains))||!sample.Add(v))return false;
                }
            }
            return Assess("password12345678").Contains("common")&&Assess("aaaaaaaaaaaaaaaa").Contains("Repetitive")&&Assess("abc").Contains("short");
        }catch{return false;}
    }
}
static class PasswordPanel {
    static readonly Color Black=Color.FromArgb(16,16,16),Field=Color.FromArgb(34,34,34),White=Color.FromArgb(238,237,231),Muted=Color.FromArgb(170,170,164);
    public static void Open(IWin32Window owner){
        using var f=new Form{Text="SHŪNYA / Password tools",ClientSize=new Size(620,565),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.None,BackColor=Black,ForeColor=White,ShowInTaskbar=false,AutoScaleMode=AutoScaleMode.None};
        Label L(string text,int x,int y,int w,int h,int size=10,Color? color=null){var l=new Label{Text=text,Font=Typography.Make(size),ForeColor=color??White,Location=new Point(x,y),Size=new Size(w,h),TextAlign=ContentAlignment.MiddleLeft};f.Controls.Add(l);return l;}
        Button B(string text,int x,int y,int w,Action action){var b=new MonoButton{Text=text,Font=Typography.Make(10),BackColor=Field,ForeColor=White,Pill=true,Location=new Point(x,y),Size=new Size(w,36),Cursor=Cursors.Hand};b.Click+=(_,_)=>action();f.Controls.Add(b);return b;}
        L("PASSWORD TOOLS  /  LOCAL",24,12,520,44,17);
        var close=B("×",554,16,40,()=>f.Close());close.DialogResult=DialogResult.Cancel;f.CancelButton=close;
        L("01  /  GENERATE",24,70,560,26,10,Muted);
        int length=24;bool symbols=true;
        var lengthLabel=L("24 characters",80,104,190,36);
        var outBox=new TextBox{Font=Typography.Make(13),ReadOnly=true,UseSystemPasswordChar=true,BackColor=Field,ForeColor=White,BorderStyle=BorderStyle.FixedSingle,Location=new Point(24,157),Size=new Size(570,35)};
        f.Controls.Add(outBox);
        var message=L("",24,255,570,36,10,Muted);
        void Generate(){outBox.Text=PasswordTools.Generate(length,symbols);message.Text="Generated locally. Nothing saved.";}
        B("−",24,104,46,()=>{length=Math.Max(16,length-2);lengthLabel.Text=length+" characters";Generate();});
        B("+",267,104,46,()=>{length=Math.Min(64,length+2);lengthLabel.Text=length+" characters";Generate();});
        Button? sym=null;sym=B("Symbols: ON",380,104,214,()=>{symbols=!symbols;sym!.Text=symbols?"Symbols: ON":"Symbols: OFF";Generate();});
        B("Generate",24,204,180,Generate);
        var reveal=B("Reveal",219,204,150,()=>{outBox.UseSystemPasswordChar=!outBox.UseSystemPasswordChar;});
        B("Copy",384,204,210,()=>{try{Clipboard.SetText(outBox.Text);message.Text="Copied. Your OS clipboard may retain it.";}catch{message.Text="Clipboard unavailable.";}});
        L("02  /  CHECK A PASSWORD",24,310,570,26,10,Muted);
        var input=new TextBox{Font=Typography.Make(13),UseSystemPasswordChar=true,BackColor=Field,ForeColor=White,BorderStyle=BorderStyle.FixedSingle,Location=new Point(24,348),Size=new Size(570,32),PlaceholderText="Enter a password",MaxLength=512};f.Controls.Add(input);
        var rating=L("Enter a password to check locally.",24,390,570,60,10,White);
        input.TextChanged+=(_,_)=>rating.Text=PasswordTools.Assess(input.Text);
        B("Clear input",24,457,190,()=>input.Clear());
        L("Local heuristic only. No breach lookup, storage or autofill.\nPrefer unique random passwords and multifactor authentication.",24,505,570,48,9,Muted);
        f.Paint+=(_,e)=>{using var pen=new Pen(Color.FromArgb(105,105,100));e.Graphics.DrawRectangle(pen,0,0,f.ClientSize.Width-1,f.ClientSize.Height-1);};
        f.FormClosed+=(_,_)=>{outBox.Clear();input.Clear();};
        Generate();f.ShowDialog(owner);
    }
}
