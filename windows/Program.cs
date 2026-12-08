using System.Text.Json;
using System.Drawing.Drawing2D;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Shunya;
static class Program {
    [STAThread] static void Main() {
        ApplicationConfiguration.Initialize();
        using var mutex = new Mutex(true, @"Local\ShunyaBrowser-0.1", out bool first);
        if (!first) { MessageBox.Show("SHŪNYA is already running."); return; }
        Application.Run(new Browser());
    }
}
sealed class Node {
    public string Url { get; set; } = "https://duckduckgo.com/";
    public string Title { get; set; } = "New space";
    public string Workspace { get; set; } = "General";
    public bool Pinned { get; set; }
}
sealed class State {
    public List<Node> Nodes { get; set; } = new();
    public int Active { get; set; }
    public string Preset { get; set; } = "Classic";
    public Dictionary<string,string> Custom { get; set; } = new();
    public HashSet<string> Exceptions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool AutoGroup { get; set; } = true;
    public bool WarnUnload { get; set; } = true;
    public bool MouseGestures { get; set; }
}
sealed class Browser : Form {
    static readonly Color Paper=Color.FromArgb(205,205,199), Ink=Color.FromArgb(25,26,26), Light=Color.FromArgb(240,240,233);
    readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Shunya");
    readonly Panel surface=new(){Dock=DockStyle.Fill,BackColor=Paper};
    readonly Panel shell=new(){Dock=DockStyle.Fill,BackColor=Paper};
    readonly TextBox command=new(){BorderStyle=BorderStyle.Fixed3D,Font=new Font("Consolas",14),BackColor=Light,ForeColor=Ink};
    readonly Label status=new(){AutoEllipsis=true,Font=new Font("Consolas",9),ForeColor=Ink};
    readonly FlowLayoutPanel toolbar=new(){WrapContents=true,BackColor=Paper};
    readonly State state;
    readonly Constellation map;
    CoreWebView2Environment? env;
    WebView2? view;
    bool busy,overlay=true,fullscreen=true,closing;
    int downloads;
    string profile="Strict",saveError="";
    Dictionary<string,Keys> shortcuts=new();
    public Browser() {
        Text="SHŪNYA"; MinimumSize=new Size(700,480); BackColor=Paper; KeyPreview=true;
        FormBorderStyle=FormBorderStyle.None; WindowState=FormWindowState.Maximized;
        Directory.CreateDirectory(root); state=Load(); if(state.Nodes.Count==0)state.Nodes.Add(new Node());
        state.Active=Math.Clamp(state.Active,0,state.Nodes.Count-1);
        map=new Constellation(state,SelectNode){BackColor=Paper,TabStop=false};
        Controls.Add(surface);surface.Controls.Add(shell);
        var head=new Label{Text="S H Ū N Y A   /   0.1",AutoSize=true,Font=new Font("Consolas",19,FontStyle.Bold),ForeColor=Ink,Location=new Point(24,18)};
        shell.Controls.AddRange(new Control[]{head,command,map,toolbar,status});
        AddButton("OPEN ↵",RunCommand);AddButton("NEW",NewEntry);AddButton("RESUME",HideOverlay);AddButton("CLOSE",CloseNode);
        AddButton("WORKSPACE",RenameSpace);AddButton("PIN",TogglePin);AddButton("PRIVACY",Privacy);AddButton("SETTINGS",Settings);AddButton("HELP",Help);
        var menu=new ContextMenuStrip();menu.Items.Add("Move to workspace",null,(_,_)=>RenameSpace());menu.Items.Add("Pin/unpin",null,(_,_)=>TogglePin());map.ContextMenuStrip=menu;
        shell.Resize+=(_,_)=>LayoutShell();
        command.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;RunCommand();}};
        LoadKeys();LayoutShell();command.Text=Current.Url;UpdateStatus();
        Shown+=async (_,_)=>await ActivateNode();
        FormClosing+=(_,e)=>{if(downloads>0&&MessageBox.Show("Downloads are running. Exit anyway?",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes){e.Cancel=true;return;}closing=true;Save();view?.Dispose();};
    }
    Node Current=>state.Nodes[state.Active];
    static bool IsWeb(string? url)=>Uri.TryCreate(url,UriKind.Absolute,out var u)&&(u.Scheme=="https"||u.Scheme=="http")&&!string.IsNullOrWhiteSpace(u.Host)&&string.IsNullOrEmpty(u.UserInfo);
    static string Host(string url)=>Uri.TryCreate(url,UriKind.Absolute,out var u)?u.IdnHost.ToLowerInvariant():"";
    State Load(){
        foreach(var file in new[]{"session.json","session.bak"})try{
            var p=Path.Combine(root,file);if(!File.Exists(p))continue;
            var s=JsonSerializer.Deserialize<State>(File.ReadAllText(p));
            if(s==null||s.Nodes==null||s.Custom==null||s.Exceptions==null)continue;
            s.Nodes=s.Nodes.Where(n=>n!=null&&IsWeb(n.Url)).ToList();
            s.Exceptions=new HashSet<string>(s.Exceptions,StringComparer.OrdinalIgnoreCase);
            foreach(var n in s.Nodes){n.Title??=Host(n.Url);n.Workspace??="General";}
            return s;
        }catch{}
        return new State();
    }
    void Save(){try{
        var p=Path.Combine(root,"session.json");var tmp=p+".tmp";
        File.WriteAllText(tmp,JsonSerializer.Serialize(state,new JsonSerializerOptions{WriteIndented=true}));
        if(File.Exists(p))File.Replace(tmp,p,Path.Combine(root,"session.bak"));else File.Move(tmp,p);
        saveError="";
    }catch(Exception e){saveError=e.Message;}UpdateStatus();}
    static string Normalize(string s){
        s=s.Trim();if(IsWeb(s))return s;
        if(s.Contains("://")||s.StartsWith("javascript:",StringComparison.OrdinalIgnoreCase)||s.StartsWith("file:",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Only HTTP(S) URLs are supported.");
        if(!s.Any(char.IsWhiteSpace)&&s.Contains('.')&&IsWeb("https://"+s))return "https://"+s;
        return "https://duckduckgo.com/?q="+Uri.EscapeDataString(s);
    }
    string ProfileFor(string u)=>state.Exceptions.Contains(Host(u))?"Compatibility":"Strict";
    async Task ActivateNode(){
        if(busy||closing)return;busy=true;UpdateStatus();
        try{
            var old=view;view=null;if(old!=null){surface.Controls.Remove(old);old.Dispose();}
            profile=ProfileFor(Current.Url);
            env??=await CoreWebView2Environment.CreateAsync(null,Path.Combine(root,"WebView2"));
            if(closing)return;
            var w=new WebView2{Dock=DockStyle.Fill,Visible=false,DefaultBackgroundColor=Color.White};
            view=w;surface.Controls.Add(w);_=w.Handle;
            var opts=env.CreateCoreWebView2ControllerOptions();opts.ProfileName=profile;
            await w.EnsureCoreWebView2Async(env,opts);
            if(closing||view!=w)return;
            var c=w.CoreWebView2;
            c.Profile.PreferredTrackingPreventionLevel=profile=="Strict"?CoreWebView2TrackingPreventionLevel.Strict:CoreWebView2TrackingPreventionLevel.Balanced;
            c.Settings.AreHostObjectsAllowed=false;c.Settings.IsWebMessageEnabled=false;
            c.Settings.AreBrowserAcceleratorKeysEnabled=false;c.Settings.AreDevToolsEnabled=false;
            c.Settings.AreDefaultScriptDialogsEnabled=true;
            c.NavigationStarting+=(_,e)=>{
                if(view!=w||closing){e.Cancel=true;return;}
                if(!IsWeb(e.Uri)){if(e.Uri!="about:blank")e.Cancel=true;return;}
                if(ProfileFor(e.Uri)!=profile){e.Cancel=true;string target=e.Uri;BeginInvoke(new Action(async()=>{
                    if(view!=w||busy||closing)return;
                    if(downloads>0){Error("Finish active downloads before switching privacy profiles.");return;}
                    Current.Url=target;Save();await ActivateNode();
                }));}
            };
            c.SourceChanged+=(_,_)=>{if(view==w&&IsWeb(c.Source)){Current.Url=c.Source;Save();}};
            c.DocumentTitleChanged+=(_,_)=>{if(view==w){Current.Title=c.DocumentTitle;Save();}};
            c.NavigationCompleted+=(_,e)=>{if(view==w&&!e.IsSuccess)status.Text="Navigation: "+e.WebErrorStatus;};
            c.NewWindowRequested+=(_,e)=>{e.Handled=true;string u=e.Uri;if(IsWeb(u))BeginInvoke(new Action(()=>{if(view==w&&!busy)OpenNew(u);}));};
            c.ProcessFailed+=(_,e)=>{if(view==w&&!closing)BeginInvoke(new Action(()=>{if(view!=w||closing)return;surface.Controls.Remove(w);w.Dispose();view=null;ShowOverlay();status.Text="Renderer stopped. Use :reload.";}));};
            c.DownloadStarting+=(_,e)=>{downloads++;var op=e.DownloadOperation;bool counted=true;void Done(){if(counted&&op.State!=CoreWebView2DownloadState.InProgress){counted=false;downloads=Math.Max(0,downloads-1);UpdateStatus();}}op.StateChanged+=(_,_)=>Done();Done();UpdateStatus();};
            w.KeyDown+=(_,e)=>{if(TryKey(e.KeyData)){e.Handled=true;e.SuppressKeyPress=true;}};
            w.MouseUp+=(_,e)=>{if(state.MouseGestures){if(e.Button==MouseButtons.XButton1)Go(-1);if(e.Button==MouseButtons.XButton2)Go(1);}};
            c.Navigate(Current.Url);
            if(!overlay){w.Visible=true;w.BringToFront();w.Focus();}else{shell.BringToFront();command.Focus();command.SelectAll();}
            Save();
        }catch(Exception e){if(view!=null){surface.Controls.Remove(view);view.Dispose();view=null;}ShowOverlay();Error("WebView2 initialization failed. Verify the Evergreen WebView2 Runtime is installed.\n\n"+e.Message);}
        finally{busy=false;UpdateStatus();}
    }
    bool CanUnload()=>!busy&&!closing&&(downloads==0||WarnDownloads())&&(!state.WarnUnload||view==null||MessageBox.Show("Unload this website? Unsaved forms, playback and live history can be lost.",Text,MessageBoxButtons.YesNo)==DialogResult.Yes);
    bool WarnDownloads(){Error("Finish active downloads before switching nodes.");return false;}
    async void SelectNode(int i){if(i<0||i>=state.Nodes.Count||busy)return;if(i==state.Active&&view!=null){HideOverlay();return;}if(!CanUnload())return;state.Active=i;Save();overlay=false;shell.Hide();await ActivateNode();}
    async void OpenNew(string u){if(!CanUnload())return;state.Nodes.Add(new Node{Url=u,Title=Host(u),Workspace=state.AutoGroup?Host(u):Current.Workspace});state.Active=state.Nodes.Count-1;Save();overlay=false;shell.Hide();await ActivateNode();}
    async void Navigate(string u){if(busy)return;if(view?.CoreWebView2==null||ProfileFor(u)!=profile){if(!CanUnload())return;Current.Url=u;Current.Title=Host(u);Save();overlay=false;shell.Hide();await ActivateNode();}else{HideOverlay();view.CoreWebView2.Navigate(u);}}
    void NewEntry(){ShowOverlay();command.Text=":new ";command.SelectionStart=command.TextLength;}
    void RunCommand(){string s=command.Text.Trim();if(s.Length==0)return;try{if(!s.StartsWith(':')){Navigate(Normalize(s));return;}var p=s.Split(' ',2,StringSplitOptions.TrimEntries);string a=p.Length>1?p[1]:"";switch(p[0].ToLowerInvariant()){
        case ":new":if(a.Length>0)OpenNew(Normalize(a));else NewEntry();break;
        case ":close":CloseNode();break;case ":reload":Reload();break;case ":back":Go(-1);break;case ":forward":Go(1);break;
        case ":workspace":if(a.Length>0){Current.Workspace=a;Save();}else RenameSpace();break;
        case ":pin":TogglePin();break;case ":privacy":Privacy();break;case ":settings":Settings();break;case ":help":Help();break;
        case ":fullscreen":ToggleFullscreen();break;case ":quit":Close();break;case ":copy":Clipboard.SetText(Current.Url);break;
        case ":resume":HideOverlay();break;default:Error("Unknown command. Use :help.");break;
    }}catch(Exception e){Error(e.Message);}}
    async void CloseNode(){if(!CanUnload())return;if(Current.Pinned&&MessageBox.Show("Close pinned node?",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;state.Nodes.RemoveAt(state.Active);if(state.Nodes.Count==0)state.Nodes.Add(new Node());state.Active=Math.Clamp(state.Active,0,state.Nodes.Count-1);Save();overlay=false;shell.Hide();await ActivateNode();}
    void Reload(){if(busy)return;if(view?.CoreWebView2!=null){HideOverlay();view.CoreWebView2.Reload();}else{overlay=false;shell.Hide();_=ActivateNode();}}
    void Go(int n){if(busy)return;var c=view?.CoreWebView2;if(c==null)return;HideOverlay();if(n<0&&c.CanGoBack)c.GoBack();if(n>0&&c.CanGoForward)c.GoForward();}
    void ShowOverlay(){overlay=true;if(view!=null)view.Visible=false;shell.Show();shell.BringToFront();command.Text=Current.Url;command.Focus();command.SelectAll();UpdateStatus();}
    void HideOverlay(){if(view?.CoreWebView2==null||busy)return;overlay=false;shell.Hide();view.Visible=true;view.BringToFront();view.Focus();}
    void ToggleFullscreen(){fullscreen=!fullscreen;WindowState=FormWindowState.Normal;FormBorderStyle=fullscreen?FormBorderStyle.None:FormBorderStyle.Sizable;WindowState=FormWindowState.Maximized;}
    void TogglePin(){Current.Pinned=!Current.Pinned;Save();}
    void RenameSpace(){string? s=Prompt("Move current node to workspace",Current.Workspace);if(!string.IsNullOrWhiteSpace(s)){Current.Workspace=s.Trim();Save();}}
    async void Privacy(){if(busy)return;string h=Host(Current.Url);bool compat=state.Exceptions.Contains(h);if(MessageBox.Show(h+"\n\n"+(compat?"Return to strict tracking prevention?":"Use balanced tracking prevention for this exact host? Sign-in may need repeating."),Text,MessageBoxButtons.YesNo)!=DialogResult.Yes||!CanUnload())return;if(compat)state.Exceptions.Remove(h);else state.Exceptions.Add(h);Save();await ActivateNode();}
    void Settings(){using var f=new SettingsForm(state);if(f.ShowDialog(this)==DialogResult.OK){LoadKeys();Save();}}
    void Help(){MessageBox.Show(string.Join("\n",shortcuts.Select(x=>x.Value+"    "+x.Key))+"\n\nF1 always opens help; Esc resumes; Ctrl+Space summons the nucleus.\nCommands: :new URL, :close, :reload, :back, :forward, :workspace NAME, :pin, :privacy, :settings, :copy, :fullscreen, :quit, :resume.\nInactive pages are unloaded and lose live state. Verify the actual address in the nucleus before entering sensitive information.","SHŪNYA / manual");}
    void LoadKeys(){shortcuts=KeyDefaults.For(state.Preset);foreach(var kv in state.Custom)if(shortcuts.ContainsKey(kv.Key)&&KeyDefaults.Parse(kv.Value,out var k))shortcuts[kv.Key]=k;}
    bool TryKey(Keys k){string? a=k==Keys.F1?"Help":k==(Keys.Control|Keys.Space)?"Nucleus":k==Keys.Escape&&overlay?"Resume":shortcuts.FirstOrDefault(x=>x.Value==k).Key;if(a==null)return false;BeginInvoke(new Action(()=>{if(closing)return;switch(a){case "Nucleus":if(overlay)HideOverlay();else ShowOverlay();break;case "Resume":HideOverlay();break;case "New":NewEntry();break;case "Close":CloseNode();break;case "Next":SelectNode((state.Active+1)%state.Nodes.Count);break;case "Previous":SelectNode((state.Active+state.Nodes.Count-1)%state.Nodes.Count);break;case "Back":Go(-1);break;case "Forward":Go(1);break;case "Reload":Reload();break;case "Fullscreen":ToggleFullscreen();break;case "Help":Help();break;case "Settings":Settings();break;case "Copy address":Clipboard.SetText(Current.Url);break;}}));return true;}
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)=>TryKey(keyData)||base.ProcessCmdKey(ref msg,keyData);
    void LayoutShell(){int w=shell.ClientSize.Width,h=shell.ClientSize.Height;command.SetBounds(24,63,Math.Max(100,w-48),32);map.SetBounds(24,109,Math.Max(100,w-48),Math.Max(80,h-222));toolbar.SetBounds(24,Math.Max(200,h-104),Math.Max(100,w-48),64);status.SetBounds(24,Math.Max(220,h-32),Math.Max(100,w-48),22);}
    void AddButton(string t,Action a){var b=new Button{Text=t,AutoSize=true,Height=32,FlatStyle=FlatStyle.Standard,BackColor=Paper,ForeColor=Ink,Font=new Font("Consolas",10)};b.Click+=(_,_)=>a();toolbar.Controls.Add(b);}
    void UpdateStatus(){if(IsDisposed)return;map?.Invalidate();if(state.Nodes.Count==0)return;status.Text=saveError.Length>0?"SESSION SAVE FAILED: "+saveError:$"{(busy?"LOADING":"READY")} / {state.Nodes.Count} NODE(S) · {(view==null?0:1)} VIEW / {ProfileFor(Current.Url).ToUpperInvariant()} / {Current.Url}";}
    void Error(string s)=>MessageBox.Show(this,s,"SHŪNYA",MessageBoxButtons.OK,MessageBoxIcon.Information);
    string? Prompt(string title,string value){using var f=new Form{Text=title,Size=new Size(480,150),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Paper};var t=new TextBox{Dock=DockStyle.Top,Text=value};var b=new Button{Text="OK",Dock=DockStyle.Bottom,DialogResult=DialogResult.OK};f.Controls.Add(t);f.Controls.Add(b);f.AcceptButton=b;return f.ShowDialog(this)==DialogResult.OK?t.Text:null;}
}
static class KeyDefaults{
    public static Dictionary<string,Keys> For(string p){var d=new Dictionary<string,Keys>{{"New",Keys.Control|Keys.T},{"Close",Keys.Control|Keys.W},{"Next",Keys.Control|Keys.Tab},{"Previous",Keys.Control|Keys.Shift|Keys.Tab},{"Back",Keys.Alt|Keys.Left},{"Forward",Keys.Alt|Keys.Right},{"Reload",Keys.Control|Keys.R},{"Fullscreen",Keys.F11},{"Settings",Keys.Control|Keys.Shift|Keys.O},{"Copy address",Keys.Control|Keys.Shift|Keys.C}};
        if(p=="Vi-inspired"){d["New"]=Keys.Alt|Keys.N;d["Close"]=Keys.Alt|Keys.X;d["Next"]=Keys.Alt|Keys.J;d["Previous"]=Keys.Alt|Keys.K;d["Back"]=Keys.Alt|Keys.H;d["Forward"]=Keys.Alt|Keys.L;d["Reload"]=Keys.Alt|Keys.R;}return d;}
    public static bool Parse(string s,out Keys k){k=Keys.None;try{if(new KeysConverter().ConvertFromString(s) is Keys v){var code=v&Keys.KeyCode;if(v==Keys.F1||v==(Keys.Control|Keys.Space)||v==Keys.Escape||code==Keys.None)return false;if((v&Keys.Modifiers)==Keys.None&&((int)code<(int)Keys.F2||(int)code>(int)Keys.F24))return false;k=v;return true;}}catch{}return false;}
    public static string Format(Keys k)=>new KeysConverter().ConvertToString(k)??k.ToString();
}
sealed class SettingsForm:Form{
    readonly State state;readonly ComboBox preset=new(){DropDownStyle=ComboBoxStyle.DropDownList};
    readonly DataGridView grid=new(){AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
    readonly CheckBox auto=new(){Text="Automatically group by hostname",AutoSize=true},mouse=new(){Text="Mouse navigation buttons (where supported)",AutoSize=true},warn=new(){Text="Confirm before unloading",AutoSize=true};
    public SettingsForm(State s){state=s;Text="SHŪNYA / settings";Size=new Size(600,630);MinimumSize=new Size(520,500);StartPosition=FormStartPosition.CenterParent;BackColor=Color.Silver;
        var p=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=1,RowCount=7};
        p.RowStyles.Add(new RowStyle(SizeType.Absolute,28));p.RowStyles.Add(new RowStyle(SizeType.Absolute,35));p.RowStyles.Add(new RowStyle(SizeType.Percent,100));for(int i=0;i<3;i++)p.RowStyles.Add(new RowStyle(SizeType.Absolute,30));p.RowStyles.Add(new RowStyle(SizeType.Absolute,42));Controls.Add(p);
        p.Controls.Add(new Label{Text="KEYBOARD MAP / Ctrl+Space and F1 reserved",AutoSize=true},0,0);
        preset.Items.AddRange(new object[]{"Classic","Vi-inspired"});preset.SelectedItem=s.Preset;if(preset.SelectedIndex<0)preset.SelectedIndex=0;p.Controls.Add(preset,0,1);
        grid.Dock=DockStyle.Fill;grid.Columns.Add("action","Action");grid.Columns.Add("key","Shortcut");grid.Columns[0].ReadOnly=true;p.Controls.Add(grid,0,2);
        auto.Checked=s.AutoGroup;mouse.Checked=s.MouseGestures;warn.Checked=s.WarnUnload;p.Controls.Add(auto,0,3);p.Controls.Add(mouse,0,4);p.Controls.Add(warn,0,5);
        var b=new Button{Text="SAVE",Dock=DockStyle.Fill};p.Controls.Add(b,0,6);b.Click+=(_,_)=>Commit();
        Populate(true);preset.SelectedIndexChanged+=(_,_)=>Populate(false);
    }
    void Populate(bool custom){grid.Rows.Clear();foreach(var kv in KeyDefaults.For(preset.Text))grid.Rows.Add(kv.Key,custom&&state.Custom.TryGetValue(kv.Key,out var k)?k:KeyDefaults.Format(kv.Value));}
    void Commit(){grid.EndEdit();var d=new Dictionary<string,string>();var used=new HashSet<Keys>();foreach(DataGridViewRow row in grid.Rows){var a=Convert.ToString(row.Cells[0].Value)??"";var k=Convert.ToString(row.Cells[1].Value)??"";if(!KeyDefaults.Parse(k,out var key)||!used.Add(key)){MessageBox.Show("Invalid, reserved or duplicate shortcut: "+k);return;}d[a]=KeyDefaults.Format(key);}state.Preset=preset.Text;state.Custom=d;state.AutoGroup=auto.Checked;state.MouseGestures=mouse.Checked;state.WarnUnload=warn.Checked;DialogResult=DialogResult.OK;Close();}
}
sealed class Constellation:Control{
    readonly State state;readonly Action<int> select;readonly List<(Rectangle Bounds,int Index)> hits=new();int page;const int PerPage=8;
    public Constellation(State s,Action<int> action){state=s;select=action;DoubleBuffered=true;SetStyle(ControlStyles.ResizeRedraw,true);AccessibleName="Website constellation";}
    protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);hits.Clear();if(Width<80||Height<80)return;
        using var dark=new SolidBrush(Color.FromArgb(32,33,33));using var white=new SolidBrush(Color.FromArgb(239,239,231));using var pen=new Pen(Color.FromArgb(78,79,77));using var bevel=new Pen(Color.FromArgb(247,247,240));using var small=new Font("Consolas",9);using var bold=new Font("Consolas",10,FontStyle.Bold);using var sf=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap};
        g.DrawLine(pen,0,0,Width-1,0);g.DrawLine(pen,0,0,0,Height-1);g.DrawLine(bevel,0,Height-1,Width-1,Height-1);g.DrawLine(bevel,Width-1,0,Width-1,Height-1);
        int max=Math.Max(0,(state.Nodes.Count-1)/PerPage);page=Math.Clamp(page,0,max);
        g.DrawString($"NETWORK / {state.Nodes.Select(n=>n.Workspace).Distinct().Count()} CLUSTERS / {page+1}:{max+1}",small,dark,12,10);g.DrawString("Wheel: more nodes · Ctrl+Tab: next",small,dark,12,Height-20);
        float cx=Width/2f,cy=Height/2f,rx=Math.Max(40,cx-100),ry=Math.Max(30,cy-55);g.DrawEllipse(pen,cx-rx,cy-ry,rx*2,ry*2);
        var nodes=state.Nodes.Select((n,i)=>(n,i)).OrderBy(x=>x.n.Workspace).ThenBy(x=>x.i).Skip(page*PerPage).Take(PerPage).ToArray();
        var positions=new List<(Node n,int i,PointF p)>();for(int j=0;j<nodes.Length;j++){double a=-Math.PI/2+2*Math.PI*j/Math.Max(1,nodes.Length);var p=new PointF(cx+(float)Math.Cos(a)*rx,cy+(float)Math.Sin(a)*ry);positions.Add((nodes[j].n,nodes[j].i,p));g.DrawLine(pen,cx,cy,p.X,p.Y);}
        using var blob=new GraphicsPath();blob.AddClosedCurve(new[]{new PointF(cx-37,cy-3),new PointF(cx-20,cy-32),new PointF(cx+10,cy-25),new PointF(cx+34,cy-13),new PointF(cx+25,cy+23),new PointF(cx-12,cy+31)},0.7f);g.FillPath(dark,blob);using var sym=new Font("Consolas",20,FontStyle.Bold);g.DrawString("Ø",sym,white,new RectangleF(cx-25,cy-25,50,50),sf);
        foreach(var entry in positions){bool active=entry.i==state.Active;var b=new Rectangle((int)entry.p.X-65,(int)entry.p.Y-22,130,44);g.FillRectangle(active?dark:white,b);g.DrawRectangle(pen,b);if(!active){g.DrawLine(bevel,b.Left+1,b.Top+1,b.Right-1,b.Top+1);g.DrawLine(bevel,b.Left+1,b.Top+1,b.Left+1,b.Bottom-1);}var brush=active?white:dark;g.DrawString((entry.n.Pinned?"+ ":"")+entry.n.Title,bold,brush,new RectangleF(b.X+3,b.Y+2,124,21),sf);g.DrawString(entry.n.Workspace,small,brush,new RectangleF(b.X+3,b.Y+23,124,18),sf);hits.Add((b,entry.i));}
    }
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left)foreach(var h in hits)if(h.Bounds.Contains(e.Location)){select(h.Index);return;}}
    protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);page+=e.Delta<0?1:-1;Invalidate();}
}
