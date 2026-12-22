package dev.shunya.browser;

import android.app.*;
import android.os.*;
import android.content.*;
import android.graphics.*;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.view.*;
import android.view.inputmethod.*;
import android.webkit.*;
import android.widget.*;
import org.json.*;
import java.util.*;

public final class MainActivity extends Activity {
    private static final int PAPER=0xffc5c5bf, INK=0xff202020, FIELD=0xffe8e8e0;
    private final ArrayList<Node> nodes=new ArrayList<>();
    private final Set<String> exceptions=new HashSet<>();
    private FrameLayout root;
    private LinearLayout overlay;
    private WebView web;
    private EditText query;
    private int active=-1;
    private boolean warn=true, autoGroup=true, two=false;
    private float touchX,touchY,otherX,otherY;
    private long touchTime;
    private String preset="classic";
    private JSONObject keys=new JSONObject();
    private ValueCallback<Uri[]> chooser;
    private View video;
    private WebChromeClient.CustomViewCallback videoCallback;
    static final class Node {
        String url="about:blank",title="New node",group="Unsorted";
        boolean pinned;
        JSONObject json() throws JSONException { return new JSONObject().put("url",url).put("title",title).put("group",group).put("pinned",pinned); }
    }
    private int dp(float n){return (int)(getResources().getDisplayMetrics().density*n+.5f);}
    private android.content.SharedPreferences prefs(){return getSharedPreferences("shunya",MODE_PRIVATE);}
    private String host(String u){try{String h=Uri.parse(u).getHost();return h==null?"":h.toLowerCase(Locale.ROOT);}catch(Exception e){return "";}}
    private boolean valid(String u){if(u==null)return false;String s=Uri.parse(u).getScheme();return ("https".equalsIgnoreCase(s)||"http".equalsIgnoreCase(s))&&!host(u).isEmpty();}
    private String address(String s){s=s.trim();if(s.isEmpty()||s.equals("about:blank"))return "about:blank";if(valid(s))return s;if(!s.contains(" ")&&!s.contains("://")&&s.contains(".")&&valid("https://"+s))return "https://"+s;return "https://duckduckgo.com/?q="+Uri.encode(s);}
    private Node current(){return active>=0&&active<nodes.size()?nodes.get(active):null;}
    private void save(){try{JSONArray a=new JSONArray();for(Node n:nodes)a.put(n.json());prefs().edit().putString("nodes",a.toString()).putInt("active",active).putBoolean("warn",warn).putBoolean("auto",autoGroup).putString("preset",preset).putString("keys",keys.toString()).putStringSet("exceptions",new HashSet<>(exceptions)).apply();}catch(JSONException ignored){}}
    private void load(){try{JSONArray a=new JSONArray(prefs().getString("nodes","[]"));for(int i=0;i<a.length();i++){JSONObject j=a.getJSONObject(i);Node n=new Node();n.url=j.optString("url","about:blank");n.title=j.optString("title","New node");n.group=j.optString("group","Unsorted");n.pinned=j.optBoolean("pinned");nodes.add(n);}active=prefs().getInt("active",-1);if(active<0||active>=nodes.size())active=nodes.isEmpty()?-1:0;warn=prefs().getBoolean("warn",true);autoGroup=prefs().getBoolean("auto",true);preset=prefs().getString("preset","classic");keys=new JSONObject(prefs().getString("keys","{}"));exceptions.addAll(prefs().getStringSet("exceptions",Collections.emptySet()));}catch(Exception e){nodes.clear();active=-1;}}
    @Override public void onCreate(Bundle b){super.onCreate(b);load();root=new FrameLayout(this);root.setBackgroundColor(PAPER);setContentView(root);root.setOnApplyWindowInsetsListener((v,i)->{if(Build.VERSION.SDK_INT>=30){android.graphics.Insets s=i.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.displayCutout());android.graphics.Insets k=i.getInsets(WindowInsets.Type.ime());v.setPadding(s.left,s.top,s.right,Math.max(s.bottom,k.bottom));}else v.setPadding(i.getSystemWindowInsetLeft(),i.getSystemWindowInsetTop(),i.getSystemWindowInsetRight(),i.getSystemWindowInsetBottom());return i;});if(current()!=null)open(active);else{active=-1;show();}}
    private void confirm(Runnable r){if(web!=null&&warn)new AlertDialog.Builder(this).setTitle("Unload current website?").setMessage("Live forms, playback and page history will be lost. Its URL is saved.").setPositiveButton("Unload",(d,w)->r.run()).setNegativeButton("Stay",null).show();else r.run();}
    private void create(String s){confirm(()->{Node n=new Node();n.url=address(s);n.title=host(n.url).isEmpty()?"New node":host(n.url);if(autoGroup&&!host(n.url).isEmpty())n.group=host(n.url);nodes.add(n);open(nodes.size()-1);});}
    private void hideVideo(){if(video!=null){root.removeView(video);video=null;WebChromeClient.CustomViewCallback c=videoCallback;videoCallback=null;if(c!=null)c.onCustomViewHidden();}}
    private void dispose(){hideVideo();if(chooser!=null){chooser.onReceiveValue(null);chooser=null;}if(web!=null){WebView old=web;web=null;root.removeView(old);old.stopLoading();old.onPause();old.destroy();}}
    private void privacy(String url){if(web!=null)CookieManager.getInstance().setAcceptThirdPartyCookies(web,exceptions.contains(host(url)));}
    private void open(int i){if(i<0||i>=nodes.size())return;dispose();hide();active=i;final Node n=nodes.get(i);web=new WebView(this);root.addView(web,0,new FrameLayout.LayoutParams(-1,-1));WebSettings s=web.getSettings();s.setJavaScriptEnabled(true);s.setDomStorageEnabled(true);s.setAllowFileAccess(false);s.setAllowContentAccess(false);s.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);s.setSafeBrowsingEnabled(true);s.setSupportMultipleWindows(false);s.setJavaScriptCanOpenWindowsAutomatically(false);s.setMediaPlaybackRequiresUserGesture(true);CookieManager.getInstance().setAcceptCookie(true);privacy(n.url);
        web.setWebViewClient(new WebViewClient(){
            @Override public boolean shouldOverrideUrlLoading(WebView v,WebResourceRequest r){String u=r.getUrl().toString();if(valid(u)||u.equals("about:blank")){if(r.isForMainFrame())privacy(u);return false;}return true;}
            @Override public void onPageStarted(WebView v,String u,Bitmap f){if(v==web){privacy(u);if(valid(u)||u.equals("about:blank")){n.url=u;save();}}}
            @Override public void onPageFinished(WebView v,String u){if(v==web){n.title=v.getTitle()==null?host(u):v.getTitle();save();}}
            @Override public boolean onRenderProcessGone(WebView v,RenderProcessGoneDetail d){if(v==web){web=null;root.removeView(v);v.destroy();dispose();save();show();Toast.makeText(MainActivity.this,"Renderer stopped. Select the node to reload.",Toast.LENGTH_LONG).show();}return true;}
        });
        web.setWebChromeClient(new WebChromeClient(){
            @Override public void onPermissionRequest(PermissionRequest r){r.deny();}
            @Override public void onGeolocationPermissionsShowPrompt(String o,GeolocationPermissions.Callback c){c.invoke(o,false,false);}
            @Override public boolean onShowFileChooser(WebView w,ValueCallback<Uri[]> cb,FileChooserParams p){if(chooser!=null)chooser.onReceiveValue(null);chooser=cb;try{startActivityForResult(p.createIntent(),42);}catch(Exception e){chooser=null;cb.onReceiveValue(null);}return true;}
            @Override public void onShowCustomView(View v,CustomViewCallback cb){if(video!=null){cb.onCustomViewHidden();return;}video=v;videoCallback=cb;root.addView(v,new FrameLayout.LayoutParams(-1,-1));}
            @Override public void onHideCustomView(){hideVideo();}
        });
        web.setDownloadListener((u,ua,cd,mime,len)->{if(!valid(u))return;new AlertDialog.Builder(this).setTitle("Download file?").setMessage(u).setPositiveButton("Download",(d,w)->{try{DownloadManager.Request r=new DownloadManager.Request(Uri.parse(u));r.setMimeType(mime);r.addRequestHeader("User-Agent",ua);String cookies=CookieManager.getInstance().getCookie(u);if(cookies!=null)r.addRequestHeader("Cookie",cookies);r.setTitle(URLUtil.guessFileName(u,cd,mime));r.setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED);((DownloadManager)getSystemService(DOWNLOAD_SERVICE)).enqueue(r);}catch(Exception e){Toast.makeText(this,"Download failed",Toast.LENGTH_SHORT).show();}}).setNegativeButton("Cancel",null).show();});
        web.loadUrl(valid(n.url)?n.url:"about:blank");save();web.requestFocus();
    }
    @Override protected void onActivityResult(int r,int c,Intent d){super.onActivityResult(r,c,d);if(r==42&&chooser!=null){chooser.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(c,d));chooser=null;}}
    private void hide(){if(overlay!=null){((InputMethodManager)getSystemService(INPUT_METHOD_SERVICE)).hideSoftInputFromWindow(overlay.getWindowToken(),0);root.removeView(overlay);overlay=null;query=null;}if(web!=null)web.requestFocus();}
    private void toggle(){if(overlay==null)show();else if(web!=null)hide();}
    private TextView label(String s,int size){TextView t=new TextView(this);t.setText(s);t.setTextSize(size);t.setTextColor(INK);t.setTypeface(Typeface.MONOSPACE);t.setPadding(dp(5),dp(4),dp(5),dp(4));return t;}
    private android.graphics.drawable.Drawable bevel(int color){return new android.graphics.drawable.Drawable(){Paint p=new Paint();public void draw(Canvas c){Rect r=getBounds();p.setColor(color);c.drawRect(r,p);p.setStrokeWidth(dp(2));p.setColor(0xfff8f8ef);c.drawLine(r.left,r.bottom,r.left,r.top,p);c.drawLine(r.left,r.top,r.right,r.top,p);p.setColor(0xff555550);c.drawLine(r.right,r.top,r.right,r.bottom,p);c.drawLine(r.left,r.bottom,r.right,r.bottom,p);}public void setAlpha(int a){p.setAlpha(a);}public void setColorFilter(ColorFilter f){p.setColorFilter(f);}public int getOpacity(){return PixelFormat.OPAQUE;}};}
    private Button button(String s,Runnable r){Button b=new Button(this);b.setText(s);b.setAllCaps(false);b.setTextColor(INK);b.setTextSize(11);b.setTypeface(Typeface.MONOSPACE);b.setBackground(bevel(PAPER));b.setPadding(dp(4),dp(4),dp(4),dp(4));b.setOnClickListener(v->r.run());return b;}
    private void show(){if(overlay!=null)return;overlay=new LinearLayout(this);overlay.setOrientation(LinearLayout.VERTICAL);overlay.setPadding(dp(12),dp(12),dp(12),dp(12));overlay.setBackground(bevel(PAPER));root.addView(overlay,new FrameLayout.LayoutParams(-1,-1));
        TextView title=label("SHŪNYA / 0.1",19);title.setTextColor(FIELD);title.setBackgroundColor(INK);overlay.addView(title);
        overlay.addView(label(current()==null?"NO ACTIVE WEBSITE":current().url,11));
        query=new EditText(this);query.setSingleLine(true);query.setTextColor(INK);query.setHintTextColor(0xff666660);query.setHint("Search the void_");query.setTypeface(Typeface.MONOSPACE);query.setBackground(bevel(FIELD));query.setPadding(dp(10),dp(8),dp(10),dp(8));query.setInputType(android.text.InputType.TYPE_CLASS_TEXT|android.text.InputType.TYPE_TEXT_VARIATION_URI);query.setImeOptions(EditorInfo.IME_ACTION_GO);overlay.addView(query);query.setOnEditorActionListener((v,a,e)->{if(a==EditorInfo.IME_ACTION_GO||(e!=null&&e.getKeyCode()==KeyEvent.KEYCODE_ENTER&&e.getAction()==KeyEvent.ACTION_DOWN)){create(query.getText().toString());return true;}return false;});
        LinearLayout nav=new LinearLayout(this);nav.addView(button("OPEN",()->create(query.getText().toString())),new LinearLayout.LayoutParams(0,dp(42),1));nav.addView(button("RESUME",()->{if(web!=null)hide();else if(current()!=null)open(active);}),new LinearLayout.LayoutParams(0,dp(42),1));nav.addView(button("RELOAD",()->{if(web!=null){web.reload();hide();}}),new LinearLayout.LayoutParams(0,dp(42),1));overlay.addView(nav);
        overlay.addView(new Constellation(),new LinearLayout.LayoutParams(-1,dp(180)));
        ScrollView scroll=new ScrollView(this);LinearLayout list=new LinearLayout(this);list.setOrientation(LinearLayout.VERTICAL);scroll.addView(list);overlay.addView(scroll,new LinearLayout.LayoutParams(-1,0,1));ArrayList<Integer> order=new ArrayList<>();for(int i=0;i<nodes.size();i++)order.add(i);order.sort(Comparator.comparing(i->nodes.get(i).group));String group=null;for(int i:order){Node n=nodes.get(i);if(!n.group.equals(group)){group=n.group;list.addView(label("/ "+group,12));}list.addView(button((i==active?"● ":"○ ")+(n.pinned?"* ":"")+n.title+" / "+host(n.url),()->switchTo(i)));}
        LinearLayout bar=new LinearLayout(this);bar.addView(button("CLOSE",this::close),new LinearLayout.LayoutParams(0,dp(48),1));bar.addView(button("PIN",()->{if(current()!=null){current().pinned=!current().pinned;save();redraw();}}),new LinearLayout.LayoutParams(0,dp(48),1));bar.addView(button("GROUP",this::group),new LinearLayout.LayoutParams(0,dp(48),1));bar.addView(button("SETTINGS",this::settings),new LinearLayout.LayoutParams(0,dp(48),1));overlay.addView(bar);overlay.setFocusableInTouchMode(true);overlay.requestFocus();
    }
    private void redraw(){hide();show();}
    private void switchTo(int i){if(i==active&&web!=null){hide();return;}confirm(()->open(i));}
    private final ArrayDeque<Node> closed = new ArrayDeque<>();

    private void reopen() {
        if (closed.isEmpty()) {
            Toast.makeText(this, "No recently closed nodes", Toast.LENGTH_SHORT).show();
            return;
        }
        confirm(() -> {
            if (closed.isEmpty()) return;
            nodes.add(closed.pop());
            open(nodes.size() - 1);
            save();
        });
    }

    private void close(){if(current()==null)return;confirm(()->{dispose();closed.push(nodes.remove(active));if(closed.size()>10)closed.removeLast();active=Math.min(active,nodes.size()-1);save();if(active>=0)open(active);else redraw();});}
    private void group(){if(current()==null)return;EditText e=new EditText(this);e.setText(current().group);new AlertDialog.Builder(this).setTitle("Workspace name").setView(e).setPositiveButton("Save",(d,w)->{String s=e.getText().toString().trim();current().group=s.isEmpty()?"Unsorted":s;save();redraw();}).setNegativeButton("Cancel",null).show();}
    private final String[] actions={"new","close","next","previous","reload","back","forward","settings"};
    private String key(String a){String k=keys.optString(a,"");if(!k.isEmpty())return k;switch(a){case "new":return "T";case "close":return "W";case "next":return preset.equals("vi")?"J":"N";case "previous":return preset.equals("vi")?"K":"P";case "reload":return "R";case "back":return preset.equals("vi")?"H":"B";case "forward":return preset.equals("vi")?"L":"F";default:return "O";}}
    private void settings(){String h=current()==null?"":host(current().url);String[] opts={"Warn before unloading: "+warn,"Auto group: "+autoGroup,"Allow third-party cookies: "+h+" / "+exceptions.contains(h),"Keyboard preset: "+preset,"Customize shortcut","Help","Clear browsing data","Reopen closed node"};new AlertDialog.Builder(this).setTitle("SHŪNYA settings").setItems(opts,(d,i)->{switch(i){case 0:warn=!warn;break;case 1:autoGroup=!autoGroup;break;case 2:if(!h.isEmpty()){if(!exceptions.add(h))exceptions.remove(h);privacy(current().url);}break;case 3:new AlertDialog.Builder(this).setTitle("Preset").setItems(new String[]{"classic","vi"},(a,b)->{preset=b==0?"classic":"vi";save();}).show();break;case 7:reopen();break;case 4:customize();break;case 5:help();break;case 6:new AlertDialog.Builder(this).setTitle("Clear saved nodes, cookies and site data?").setNegativeButton("Cancel",null).setPositiveButton("Clear",(a,b)->{if(web!=null){web.clearCache(true);web.clearHistory();}dispose();CookieManager.getInstance().removeAllCookies(x->CookieManager.getInstance().flush());WebStorage.getInstance().deleteAllData();closed.clear();exceptions.clear();nodes.clear();active=-1;save();redraw();}).show();break;}save();}).show();}
    private void customize(){new AlertDialog.Builder(this).setTitle("Bind Ctrl + key").setItems(actions,(d,i)->{EditText e=new EditText(this);e.setSingleLine(true);e.setHint("A-Z; blank resets");new AlertDialog.Builder(this).setTitle(actions[i]).setView(e).setPositiveButton("Save",(a,b)->{String k=e.getText().toString().trim().toUpperCase(Locale.ROOT);try{if(k.isEmpty())keys.remove(actions[i]);else if(k.matches("[A-Z]")){for(String other:actions)if(!other.equals(actions[i])&&key(other).equals(k)){Toast.makeText(this,"Key already assigned",Toast.LENGTH_SHORT).show();return;}keys.put(actions[i],k);}save();}catch(JSONException ignored){}}).setNegativeButton("Cancel",null).show();}).show();}
    private void help(){StringBuilder b=new StringBuilder("Two-finger tap / Ctrl+Space: nucleus\nAndroid Back: history or nucleus\nCtrl+Shift+T: reopen closed node\nCtrl+Tab / Ctrl+Shift+Tab: cycle nodes\nEsc: resume browsing\n");for(String a:actions)b.append("Ctrl+").append(key(a)).append(": ").append(a).append('\n');new AlertDialog.Builder(this).setTitle("Controls").setMessage(b.toString()).setPositiveButton("OK",null).show();}
    private void cycle(int d){if(nodes.size()>1)switchTo((active+d+nodes.size())%nodes.size());}
    @Override public boolean dispatchKeyEvent(KeyEvent e){if(e.getAction()==KeyEvent.ACTION_DOWN){int k=e.getKeyCode();if(e.isCtrlPressed() && k==KeyEvent.KEYCODE_TAB){
            if(e.getRepeatCount()==0) cycle(e.isShiftPressed() ? -1 : 1);
            return true;
        }
        if(e.isCtrlPressed() && e.isShiftPressed() && k==KeyEvent.KEYCODE_T){
            if(e.getRepeatCount()==0) reopen();
            return true;
        }
        if(e.isCtrlPressed()&&k==KeyEvent.KEYCODE_SPACE){toggle();return true;}if(k==KeyEvent.KEYCODE_ESCAPE&&overlay!=null&&web!=null){hide();return true;}if(e.isCtrlPressed()&&k>=KeyEvent.KEYCODE_A&&k<=KeyEvent.KEYCODE_Z){String l=String.valueOf((char)('A'+k-KeyEvent.KEYCODE_A));for(String a:actions)if(key(a).equals(l)){switch(a){case "new":show();query.requestFocus();((InputMethodManager)getSystemService(INPUT_METHOD_SERVICE)).showSoftInput(query,InputMethodManager.SHOW_IMPLICIT);break;case "close":close();break;case "next":cycle(1);break;case "previous":cycle(-1);break;case "reload":if(web!=null)web.reload();break;case "back":if(web!=null&&web.canGoBack())web.goBack();break;case "forward":if(web!=null&&web.canGoForward())web.goForward();break;case "settings":settings();break;}return true;}}}return super.dispatchKeyEvent(e);}
    @Override public boolean dispatchTouchEvent(MotionEvent e){int a=e.getActionMasked();if(a==MotionEvent.ACTION_DOWN){two=false;touchTime=e.getEventTime();touchX=e.getX();touchY=e.getY();}else if(a==MotionEvent.ACTION_POINTER_DOWN&&e.getPointerCount()==2){two=true;otherX=e.getX(1);otherY=e.getY(1);}else if(a==MotionEvent.ACTION_MOVE){if(Math.abs(e.getX()-touchX)>dp(20)||Math.abs(e.getY()-touchY)>dp(20)||(e.getPointerCount()>1&&(Math.abs(e.getX(1)-otherX)>dp(20)||Math.abs(e.getY(1)-otherY)>dp(20))))two=false;}else if(a==MotionEvent.ACTION_POINTER_DOWN&&e.getPointerCount()>2)two=false;else if(a==MotionEvent.ACTION_UP&&two&&e.getEventTime()-touchTime<350){two=false;MotionEvent cancel=MotionEvent.obtain(e);cancel.setAction(MotionEvent.ACTION_CANCEL);super.dispatchTouchEvent(cancel);cancel.recycle();toggle();return true;}return super.dispatchTouchEvent(e);}
    @Override public void onBackPressed(){if(video!=null){hideVideo();return;}if(overlay!=null){if(web!=null)hide();else super.onBackPressed();return;}if(web!=null&&web.canGoBack())web.goBack();else show();}
    @Override protected void onPause(){super.onPause();save();if(web!=null)web.onPause();}
    @Override protected void onResume(){super.onResume();if(web!=null)web.onResume();}
    @Override protected void onDestroy(){save();dispose();super.onDestroy();}
    private final class Constellation extends View {
        Paint p=new Paint(Paint.ANTI_ALIAS_FLAG);ArrayList<float[]> hit=new ArrayList<>();ArrayList<Integer> ids=new ArrayList<>();
        Constellation(){super(MainActivity.this);setBackground(bevel(FIELD));setContentDescription("Constellation. All sites also appear in the accessible list.");}
        @Override protected void onDraw(Canvas c){super.onDraw(c);hit.clear();ids.clear();float x=getWidth()/2f,y=getHeight()/2f,r=Math.min(x,y)*.7f;p.setStyle(Paint.Style.STROKE);p.setColor(0xff999990);c.drawOval(x-r*1.4f,y-r,x+r*1.4f,y+r,p);int count=Math.min(10,nodes.size()),start=Math.max(0,Math.min(active-4,nodes.size()-count));for(int j=0;j<count;j++){int i=start+j;double a=-Math.PI/2+2*Math.PI*j/count;float nx=x+(float)Math.cos(a)*r*1.4f,ny=y+(float)Math.sin(a)*r;p.setColor(0xff777771);c.drawLine(x,y,nx,ny,p);p.setStyle(Paint.Style.FILL);p.setColor(i==active?INK:0xff777771);c.drawCircle(nx,ny,dp(i==active?8:5),p);p.setTextAlign(Paint.Align.CENTER);p.setTypeface(Typeface.MONOSPACE);p.setTextSize(dp(9));String t=host(nodes.get(i).url);if(t.length()>13)t=t.substring(0,12)+"…";c.drawText(t,nx,ny-dp(11),p);hit.add(new float[]{nx,ny});ids.add(i);p.setStyle(Paint.Style.STROKE);}
            p.setStyle(Paint.Style.FILL);p.setColor(INK);float s=dp(23);Path b=new Path();b.moveTo(x-s,y);b.cubicTo(x-s*1.6f,y-s,x+s*.1f,y-s*1.5f,x+s*.55f,y-s*.8f);b.cubicTo(x+s*1.6f,y-s*.4f,x+s*.9f,y+s*1.4f,x,y+s);b.cubicTo(x-s*.8f,y+s*1.2f,x-s*1.4f,y+s*.5f,x-s,y);b.close();c.drawPath(b,p);p.setColor(FIELD);p.setTextAlign(Paint.Align.CENTER);p.setTextSize(dp(23));c.drawText("Ø",x,y+dp(8),p);}
        @Override public boolean onTouchEvent(MotionEvent e){if(e.getAction()==MotionEvent.ACTION_UP){performClick();for(int i=0;i<hit.size();i++)if(Math.hypot(hit.get(i)[0]-e.getX(),hit.get(i)[1]-e.getY())<dp(24)){switchTo(ids.get(i));return true;}if(query!=null){query.requestFocus();((InputMethodManager)getSystemService(INPUT_METHOD_SERVICE)).showSoftInput(query,InputMethodManager.SHOW_IMPLICIT);}return true;}return true;}
        @Override public boolean performClick(){super.performClick();return true;}
    }
}
