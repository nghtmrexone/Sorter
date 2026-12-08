using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.Win32;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;

public class Folder {
 public string Root; public string Label; public List<string> Names=new List<string>();
 public bool Auto;
 public int Delay=10;
 public string Mode="On arrival";
 public List<string> Rules=new List<string>();
 public List<string> Ignore=new List<string>();
 public override string ToString(){return Root;}
}
public class Sorter:Form {
 static string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SorterDesktop");
 static string config=Path.Combine(dir,"folders.xml");
 static string exe=Application.ExecutablePath;
 static string run=@"Software\Microsoft\Windows\CurrentVersion\Run";
 static string[] modes={"On arrival","Every 5 minutes","Every hour","Daily"};
 static int[] seconds={0,300,3600,86400};
 static Dictionary<string,string> profiles=new Dictionary<string,string>{
 {"Compressed","zip rar 7z tar gz bz2 xz tgz iso cab zst gzip lzh arj"},
 {"Documents","pdf doc docx docm odt rtf txt md xls xlsx xlsm ppt pptx pptm csv epub mobi ods odp"},
 {"Program","exe msi msix appx bat cmd ps1 sh jar apk py dll com msixbundle"},
 {"Music","mp3 wav aac ogg flac m4a opus wma aiff alac mid midi"},
 {"Video","mp4 mkv avi mov wmv flv webm m4v mpeg mpg 3gp ts vob m2ts"},
 {"Images","jpg jpeg png gif bmp svg webp tiff tif heic avif raw"},
 {"Design","psd ai eps fig blend indD xd"}};
 static List<string> Defaults(){return profiles.Take(5).Select(p=>p.Key+"="+p.Value).Concat(new[]{"Others=*"}).ToList();}
 static List<Folder> LoadFolders(){if(!File.Exists(config))return new List<Folder>();using(var s=File.OpenRead(config))return (List<Folder>)new XmlSerializer(typeof(List<Folder>)).Deserialize(s);}
 List<Folder> folders=LoadFolders();
 Folder f;
 static string Q(string x){return "\""+x+"\"";}
 static void Startup(bool on){
 using(var k=Registry.CurrentUser.CreateSubKey(run)){
 if(on)k.SetValue("SorterDesktop",Q(exe)+" --watch");else k.DeleteValue("SorterDesktop",false);}
 if(on)Process.Start(exe,"--watch");
 }
 bool Temporary {get{return f!=null&&!folders.Contains(f)&&f==temporary;}}
 Folder temporary;
 void Save(){
 if(Temporary)return;
 Directory.CreateDirectory(dir);
 var temp=config+Guid.NewGuid();
 using(var s=File.Create(temp))new XmlSerializer(typeof(List<Folder>)).Serialize(s,folders);
 if(File.Exists(config))File.Replace(temp,config,null);else File.Move(temp,config);
 File.Delete(Path.Combine(dir,"manual.flag"));Startup(folders.Any(x=>x.Auto));
 }
 static bool Same(string a,string b){return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
 static string[] Tokens(string x){return x.ToLowerInvariant().Split(new[]{' ',',',';', '\r','\n','\t'},StringSplitOptions.RemoveEmptyEntries).Select(t=>t.TrimStart('.')).Where(t=>t!="").Distinct().ToArray();}
 static bool Safe(string n){return n.Length>0&&n==n.Trim()&&!n.EndsWith(".")&&n.IndexOfAny(Path.GetInvalidFileNameChars())<0&&!System.Text.RegularExpressions.Regex.IsMatch(n,@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase);}
 static string Route(Folder d,string p){
 string n=Path.GetFileName(p),ext=Path.GetExtension(n).TrimStart('.').ToLowerInvariant(),fallback=null;
 if(d.Ignore.Any(i=>Same(i,n))||Same(n,"desktop.ini")||Same(n,"thumbs.db")||n.StartsWith("~$")||n.StartsWith(".sorter")||" crdownload partial part download tmp idman !ut opdownload !qb ".Contains(" "+ext+" "))return null;
 foreach(var r in d.Rules){var a=r.Split('=');var t=Tokens(a[1]);if(t.Contains(ext))return a[0];if(t.Contains("*"))fallback=a[0];}
 return fallback;
 }
 static string Unique(string p){string q=p;for(int i=1;File.Exists(q)||Directory.Exists(q);i++)q=Path.Combine(Path.GetDirectoryName(p),Path.GetFileNameWithoutExtension(p)+" ("+i+")"+Path.GetExtension(p));return q;}
 static long Stamp(string p){var info=new FileInfo(p);return info.LastWriteTimeUtc.Ticks^info.Length;}
 static string MoveFile(Folder d,string p){
 var dest=Route(d,p);
 if(dest==null||!Safe(dest)||!Same(Path.GetDirectoryName(p),d.Root)||Same(p,exe)||!File.Exists(p))return null;
 if((File.GetAttributes(p)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))!=0)return null;
 var sub=Path.Combine(d.Root,dest);
 Directory.CreateDirectory(sub);
 if((File.GetAttributes(sub)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked destination skipped");
 using(File.Open(p,FileMode.Open,FileAccess.Read,FileShare.None)){}
 var q=Unique(Path.Combine(sub,Path.GetFileName(p)));
 File.Move(p,q);return q;
 }
 static void Watch(){
 bool owns;
 using(var m=new Mutex(true,@"Local\SorterDesktopWatch"+(config.EndsWith("settings.xml")?"Test":""),out owns)){
 if(!owns)return;
 var pending=new Dictionary<string,Tuple<long,DateTime>>(StringComparer.OrdinalIgnoreCase);
 var due=new Dictionary<string,DateTime>();
 var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 var listeners=new List<FileSystemWatcher>();
 var wake=new AutoResetEvent(false);
 bool busy=true;
 DateTime nextScan=DateTime.MinValue;
 DateTime version=DateTime.MinValue;
 List<Folder> ds=new List<Folder>();
 while(true){
 try{
 var v=File.GetLastWriteTimeUtc(config);
 if(v!=version){
 ds=LoadFolders().Where(d=>d.Auto).ToList();if(ds.Count==0)return;version=v;due.Clear();
 foreach(var l in listeners)l.Dispose();listeners.Clear();
 foreach(var d in ds)try{
 var l=new FileSystemWatcher(d.Root);
 l.Created+=delegate{wake.Set();};l.Changed+=delegate{wake.Set();};l.Renamed+=delegate{wake.Set();};l.Deleted+=delegate{wake.Set();};l.Error+=delegate{wake.Set();};
 l.EnableRaisingEvents=true;listeners.Add(l);
 }catch(Exception){}
 busy=true;
 }
 if(!busy&&DateTime.UtcNow<nextScan&&!due.Any(x=>x.Value!=DateTime.MaxValue&&DateTime.UtcNow>=x.Value)){busy=wake.WaitOne(3000);continue;}
 busy=false;nextScan=DateTime.UtcNow.AddMinutes(2);
 var now=DateTime.UtcNow;
 var live=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 foreach(var d in ds)try{
 int interval=seconds[Array.IndexOf(modes,d.Mode)];
 if(!due.ContainsKey(d.Root))due[d.Root]=now.AddSeconds(interval);
 bool ready=interval==0||now>=due[d.Root];
 if(ready)due[d.Root]=interval==0?DateTime.MaxValue:now.AddSeconds(interval);
 foreach(var p in Directory.EnumerateFiles(d.Root))try{
 live.Add(p);
 long stamp=Stamp(p);
 Tuple<long,DateTime> old;
 if(!pending.TryGetValue(p,out old)||old.Item1!=stamp){
 pending[p]=Tuple.Create(stamp,now);
 if(interval==0&&!seen.Contains(d.Root))pending[p]=Tuple.Create(stamp,DateTime.MaxValue);
 else if(interval==0)busy=true;
 continue;}
 if(ready&&old.Item2!=DateTime.MaxValue&&(now-old.Item2).TotalSeconds<d.Delay)busy=true;
 if(ready&&(now-old.Item2).TotalSeconds>=d.Delay&&Route(d,p)!=null)MoveFile(d,p);
 }catch(IOException){}catch(UnauthorizedAccessException){}
 seen.Add(d.Root);
 }catch(Exception){}
 foreach(var p in pending.Keys.Where(p=>!live.Contains(p)).ToList())pending.Remove(p);
 using(var proc=Process.GetCurrentProcess())if(!config.EndsWith("settings.xml")&&proc.WorkingSet64>50L*1024*1024){
 File.WriteAllText(Path.Combine(dir,"manual.flag"),"Memory limit reached");
 using(var k=Registry.CurrentUser.CreateSubKey(run))k.DeleteValue("SorterDesktop",false);
 return;}
 }catch(Exception){}
 if(wake.WaitOne(3000))busy=true;
 }
 }}


 sealed class SmoothList:ListView {
 public SmoothList(){DoubleBuffered=true;}
 bool fitting,queued;
 int previous;
 public void Fit(){
 if(fitting||IsDisposed||!IsHandleCreated||Columns.Count<2)return;
 int width=ClientSize.Width;
 if(width<400)return;
 fitting=true;
 BeginUpdate();
 try{
 int last=Columns.Count-1,remaining=width;
 for(int i=0;i<last;i++){
 int desired=previous==0?width*(last==3?new[]{25,40,19}[i]:new[]{42,15}[i])/100:Columns[i].Width;
 int actual=Math.Min(desired,remaining-130-(last-i-1)*80);
 if(Columns[i].Width!=actual)Columns[i].Width=actual;
 remaining-=actual;
 }
 if(Columns[last].Width!=remaining)Columns[last].Width=remaining;
 previous=width;
 }finally{EndUpdate();fitting=false;}
 }
 void Schedule(){
 if(queued||fitting||!IsHandleCreated||IsDisposed)return;
 queued=true;BeginInvoke((Action)(()=>{queued=false;Fit();}));
 }
 protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);Schedule();}
 protected override void OnColumnWidthChanging(ColumnWidthChangingEventArgs e){
 base.OnColumnWidthChanging(e);if(fitting||previous==0)return;
 int last=Columns.Count-1;
 int available=ClientSize.Width-130;
 for(int i=0;i<last;i++)if(i!=e.ColumnIndex)available-=Columns[i].Width;
 int size=e.ColumnIndex==last?Columns[last].Width:Math.Max(80,Math.Min(available,e.NewWidth));
 if(size!=e.NewWidth){e.Cancel=true;e.NewWidth=size;}
 }
 protected override void OnColumnWidthChanged(ColumnWidthChangedEventArgs e){base.OnColumnWidthChanged(e);Schedule();}
 }
 SmoothList list;
 Label note;
 TextBox filter;
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]
 static extern IntPtr SendMessageW(IntPtr hwnd,int message,IntPtr param,string text);
 Dictionary<string,string> undo=new Dictionary<string,string>();
 Color blue=Color.FromArgb(30,83,181);
 FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoScroll=false,Margin=Padding.Empty};}
 Button Btn(string text,Action fn,bool primary=false){
 var b=new Button{Text=text,AutoSize=true,Height=35,Padding=new Padding(7,4,7,4),FlatStyle=FlatStyle.Flat,BackColor=primary?blue:Color.White,ForeColor=primary?Color.White:blue};
 b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=primary?blue:Color.LightSteelBlue;b.Click+=delegate{try{fn();}catch(Exception e){MessageBox.Show(e.Message,"Sorter");}};return b;}
 Label Lab(string s){return new Label{Text=s,AutoSize=true,Margin=new Padding(6,10,6,6)};}

 bool dark=File.Exists(Path.Combine(dir,"dark"));
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr handle,int attr,ref int value,int size);
 void Theme(Form w){
 int flag=dark?1:0;DwmSetWindowAttribute(w.Handle,20,ref flag,4);
 w.BackColor=dark?Color.FromArgb(29,29,31):Color.FromArgb(244,247,252);
 w.ForeColor=dark?Color.WhiteSmoke:Color.FromArgb(27,45,75);
 if(dark)PaintDark(w);
 }
 void PaintDark(Control parent){
 var surface=Color.FromArgb(43,43,46);
 foreach(Control c in parent.Controls){
 var grid=c as DataGridView;
 if(grid!=null){
 grid.EnableHeadersVisualStyles=false;grid.BackgroundColor=surface;
 foreach(var style in new[]{grid.DefaultCellStyle,grid.ColumnHeadersDefaultCellStyle,grid.RowHeadersDefaultCellStyle}){style.BackColor=surface;style.ForeColor=Color.WhiteSmoke;style.SelectionBackColor=Color.DimGray;style.SelectionForeColor=Color.White;}
 grid.GridColor=Color.FromArgb(71,71,74);continue;}
 if(c is Button){var b=(Button)c;bool primary=b.BackColor==blue;b.BackColor=primary?Color.White:surface;b.ForeColor=primary?Color.Black:Color.White;b.FlatAppearance.MouseOverBackColor=primary?Color.Gainsboro:Color.FromArgb(61,61,64);b.FlatAppearance.BorderColor=Color.FromArgb(71,71,74);}
 else if(c is ListView||c is TextBox||c is ComboBox||c is NumericUpDown){c.BackColor=surface;c.ForeColor=Color.WhiteSmoke;}
 else {c.BackColor=parent.BackColor;c.ForeColor=Color.WhiteSmoke;}
 PaintDark(c);
 }}

 string ShortName(Folder d){return string.IsNullOrEmpty(d.Label)?Path.GetFileName(d.Root):d.Label;}
 void NameItem(bool directory){
 if(!directory&&list.SelectedItems.Count!=1){note.Text="Select one item to give it a display name.";return;}
 string path=directory?f.Root:(string)list.SelectedItems[0].Tag;
 string prefix=Path.GetFileName(path)+"|";
 var entry=f.Names.Find(x=>x.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
 using(var w=Dialog("Display name",230)){
 var original=new TextBox{ReadOnly=true,Text=path,Left=20,Top=20,Width=640};
 var input=new TextBox{Left=20,Top=95,Width=640,MaxLength=70,Text=directory?f.Label:entry==null?"":entry.Substring(prefix.Length)};
 var hint=Lab("Short name in Sorter only. Leave blank to restore the original name.");hint.Location=new Point(18,62);
 var ok=Btn("Apply name",()=>{var value=input.Text.Trim();if(directory)f.Label=value;else{if(entry!=null)f.Names.Remove(entry);if(value!="")f.Names.Add(prefix+value);}Save();w.Close();},true);
 ok.Location=new Point(20,150);w.AcceptButton=ok;w.Controls.AddRange(new Control[]{original,hint,input,ok});w.Shown+=delegate{input.Focus();input.SelectAll();};
 w.ShowDialog(this);var query=filter.Text;Page(f);filter.Text=query;}
 }
 void Page(Folder d){
 f=d;SuspendLayout();while(Controls.Count>0)Controls[0].Dispose();
 var box=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=5,ColumnCount=1,Padding=new Padding(22)};
 foreach(int h in new[]{60,54,0,52,36})box.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
 box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Controls.Add(box);
 var head=Bar();head.Controls.Add(new PictureBox{Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Size=new Size(36,36),Margin=new Padding(2,4,12,0)});var toggle=Btn("",()=>{Directory.CreateDirectory(dir);var p=Path.Combine(dir,"dark");if(dark)File.Delete(p);else File.WriteAllText(p,"1");dark=!dark;var query=filter.Text;var selected=list.SelectedItems.Cast<ListViewItem>().Select(i=>i.Tag).ToList();Page(d);filter.Text=query;foreach(ListViewItem row in list.Items)row.Selected=selected.Contains(row.Tag);});var tools=Bar();var foot=Bar();
 list=new SmoothList{Dock=DockStyle.Fill,FullRowSelect=true,View=View.Details,BorderStyle=BorderStyle.None,HideSelection=false,ShowItemToolTips=true};
 note=Lab("");note.Dock=DockStyle.Fill;
 
 var top=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
 toggle.AutoSize=false;toggle.Size=new Size(42,42);toggle.Padding=Padding.Empty;
 toggle.AccessibleName=dark?"Light mode":"Dark mode";toggle.Anchor=AnchorStyles.Right|AnchorStyles.Top;
 toggle.Location=new Point(top.Width-44,3);
 toggle.Paint+=delegate(object sender,PaintEventArgs e){
 var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 using(var pen=new Pen(toggle.ForeColor,1.7f)){
 if(dark){g.DrawEllipse(pen,15,15,11,11);for(int i=0;i<8;i++){double a=i*Math.PI/4;float x=(float)Math.Cos(a),y=(float)Math.Sin(a);g.DrawLine(pen,20.5f+x*8,20.5f+y*8,20.5f+x*11,20.5f+y*11);}}
 else {g.DrawArc(pen,10,10,21,21,18,235);g.DrawBezier(pen,17,10,12,23,24,27,30,24);}
 }};
 top.Padding=new Padding(0,0,52,0);top.Controls.Add(head);top.Controls.Add(toggle);box.Controls.Add(top,0,0);box.Controls.Add(tools,0,1);box.Controls.Add(list,0,2);box.Controls.Add(foot,0,3);box.Controls.Add(note,0,4);
 if(d!=null)head.Controls.Add(Btn(Temporary?"Done":"<  Directories",()=>{if(Temporary){temporary=null;undo.Clear();}Page(null);}));
 if(Temporary)head.Controls.Add(Lab("SORT ONCE"));
 var title=Lab(d==null?"Your directories":ShortName(d));title.Font=new Font("Segoe UI",16,FontStyle.Bold);title.AutoSize=false;title.AutoEllipsis=true;title.Size=new Size(295,40);head.Controls.Add(title);if(d!=null&&!Temporary)head.Controls.Add(Btn("Name directory",()=>NameItem(true)));
 filter=new TextBox{Width=152,Margin=new Padding(4,8,8,3),AccessibleName="Search"};
 filter.HandleCreated+=delegate(object sender,EventArgs e){SendMessageW(((TextBox)sender).Handle,0x1501,new IntPtr(1),"Search");};
 filter.TextChanged+=delegate{RefreshRows();};
 if(d==null){
 list.Columns.Add("Directory",220);list.Columns.Add("Path",360);list.Columns.Add("Automation",190);list.Columns.Add("Destinations",130);
 tools.Controls.Add(Btn("+ Add directory",()=>{using(var picker=new FolderBrowserDialog())if(picker.ShowDialog()==DialogResult.OK)OpenRoot(picker.SelectedPath,false);},true));
 tools.Controls.Add(Lab("Find"));tools.Controls.Add(filter);
 foot.Controls.Add(Lab("Double-click a directory to review files, sorting rules and automation."));
 list.ItemActivate+=delegate{if(list.SelectedItems.Count>0)Page((Folder)list.SelectedItems[0].Tag);};list.Activation=ItemActivation.Standard;
 }else{
 list.Columns.Add("Name",376);list.Columns.Add("Type",125);list.Columns.Add("Destination / status",340);
 tools.Controls.Add(Btn(Temporary?"One-time rules":"Sorting rules",Rules));
 if(!Temporary)tools.Controls.Add(Btn(d.Auto?"Automatic: "+d.Mode:"Automation off",Automation));
 else tools.Controls.Add(Lab("Temporary settings"));
 tools.Controls.Add(Btn("Refresh",RefreshRows));tools.Controls.Add(Btn("Open folder",()=>Process.Start(d.Root)));
 if(!Temporary)tools.Controls.Add(Btn("Untrack",()=>{if(Ask("Stop tracking this directory and remove its settings? Files stay in place.")){folders.Remove(d);Save();Page(null);}}));
 tools.Controls.Add(filter);
 foot.Controls.Add(Btn("Sort selected",()=>Sort(false),true));foot.Controls.Add(Btn("Sort all visible",()=>Sort(true)));
 foot.Controls.Add(Btn("Ignore selected",()=>Ignore(true)));foot.Controls.Add(Btn("Include selected",()=>Ignore(false)));
 foot.Controls.Add(Btn("Undo manual sort",Undo));foot.Controls.Add(Btn("Display name",()=>NameItem(false)));
 list.DoubleClick+=delegate{foreach(ListViewItem row in list.SelectedItems){var p=(string)row.Tag;if(Directory.Exists(p))Process.Start(p);break;}};
 }
 if(dark){list.OwnerDraw=true;list.DrawColumnHeader+=delegate(object sender,DrawListViewColumnHeaderEventArgs e){using(var header=new SolidBrush(Color.FromArgb(54,54,58)))e.Graphics.FillRectangle(header,e.Bounds);TextRenderer.DrawText(e.Graphics,e.Header.Text,Font,Rectangle.Inflate(e.Bounds,-8,0),Color.White,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);};list.DrawSubItem+=delegate(object sender,DrawListViewSubItemEventArgs e){using(var bg=new SolidBrush(e.Item.Selected?Color.FromArgb(76,76,81):e.ItemIndex%2==0?Color.FromArgb(38,38,41):Color.FromArgb(42,42,45)))e.Graphics.FillRectangle(bg,e.Bounds);TextRenderer.DrawText(e.Graphics,e.SubItem.Text,Font,Rectangle.Inflate(e.Bounds,-8,0),e.Item.Selected?Color.White:e.Item.ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);};}
 var spacing=new ImageList{ImageSize=new Size(1,35)};
 list.SmallImageList=spacing;list.Disposed+=delegate{spacing.Dispose();};

 Theme(this);toggle.FlatAppearance.BorderSize=0;RefreshRows();ResumeLayout(true);list.Fit();
 if(SystemInformation.IsMenuAnimationEnabled){
 var timer=new System.Windows.Forms.Timer{Interval=16};var clock=Stopwatch.StartNew();
 var end=title.ForeColor;var start=title.BackColor;
 box.Disposed+=delegate{timer.Dispose();};
 timer.Tick+=delegate{double t=Math.Pow(1-Math.Min(1,clock.ElapsedMilliseconds/160.0),3);title.ForeColor=Color.FromArgb((int)(end.R+(start.R-end.R)*t),(int)(end.G+(start.G-end.G)*t),(int)(end.B+(start.B-end.B)*t));if(t<=0)timer.Dispose();};timer.Start();}
 }
 void RefreshRows(){
 list.BeginUpdate();list.Items.Clear();
 try{
 if(f==null){
 foreach(var d in folders)if((ShortName(d)+" "+d.Root).IndexOf(filter.Text,StringComparison.OrdinalIgnoreCase)>=0)list.Items.Add(new ListViewItem(new[]{ShortName(d),d.Root,d.Auto?d.Mode:"Manual",d.Rules.Count.ToString()}){Tag=d,ToolTipText=d.Root});
 note.Text=folders.Count==0?"Start by adding a folder. Automatic sorting is off by default.":folders.Count+" tracked directories";
 }else{
 foreach(var p in Directory.EnumerateFileSystemEntries(f.Root).OrderBy(x=>x)){
 var n=Path.GetFileName(p);var alias=f.Names.Find(x=>x.StartsWith(n+"|",StringComparison.OrdinalIgnoreCase));var display=alias==null?n:alias.Substring(n.Length+1);if((display+" "+n).IndexOf(filter.Text,StringComparison.OrdinalIgnoreCase)<0)continue;
 bool folder=Directory.Exists(p);string cat=Route(f,p);
 string status=f.Ignore.Any(x=>Same(x,n))?"Ignored":folder?"Folder stays in place":cat==null?"Skipped":(File.GetAttributes(p)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))!=0?"Protected":Path.GetFileName(Path.GetDirectoryName(Unique(Path.Combine(f.Root,cat,n))))+@"\"+Path.GetFileName(Unique(Path.Combine(f.Root,cat,n)));
 list.Items.Add(new ListViewItem(new[]{display,folder?"Folder":Path.GetExtension(n),status}){Tag=p,ToolTipText=p,ForeColor=status.Contains("\\")?(dark?Color.White:blue):(dark?Color.Silver:Color.DimGray)});
 }
 note.Text=list.Items.Count+" items   •   Ctrl or Shift selects multiple items. Subfolders are never scanned.";
 }
 }catch(Exception e){note.Text=e.Message;}finally{list.EndUpdate();list.Fit();}
 }
 bool Ask(string s){return MessageBox.Show(s,"Sorter",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;}
 void OpenRoot(string root,bool prompt){
 var path=new DirectoryInfo(root).FullName;
 var existing=folders.Find(x=>Same(x.Root,path));
 if(existing!=null){Page(existing);return;}
 if(Directory.GetParent(path)==null||new[]{Environment.SystemDirectory,Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),dir,Application.StartupPath}.Any(x=>x!=""&&(path+"\\").StartsWith(x+"\\",StringComparison.OrdinalIgnoreCase))){MessageBox.Show("Choose a personal folder outside system and application directories.");return;}
 var d=new Folder{Root=path,Rules=Defaults()};
 if(prompt){
 using(var w=Dialog("Add this directory to Sorter?",235)){
 var heading=Lab("How would you like to sort this folder?");heading.Location=new Point(20,16);heading.Font=new Font(Font,FontStyle.Bold);
 var location=new TextBox{Text=path,ReadOnly=true,Left=20,Top=50,Width=635};
 var hint=Lab("Sort once opens a preview. The folder and its settings will stay out of your list.");hint.Location=new Point(20,99);
 var actions=Bar();actions.Dock=DockStyle.Bottom;actions.Height=75;actions.Padding=new Padding(16,5,0,0);
 var cancel=Btn("Cancel",()=>w.Close());w.CancelButton=cancel;
 if(FromExplorer())actions.Controls.Add(Btn("Sort once",()=>w.DialogResult=DialogResult.Retry,true));
 else hint.Text="Add this folder to save its sorting rules and automation settings.";
 actions.Controls.Add(Btn("Add to Sorter list",()=>w.DialogResult=DialogResult.OK));actions.Controls.Add(cancel);
 w.Controls.AddRange(new Control[]{heading,location,hint,actions});
 var choice=w.ShowDialog(this);
 if(choice==DialogResult.Retry){temporary=d;Page(d);return;}
 if(choice!=DialogResult.OK)return;
 }}
 folders.Add(d);Save();Page(d);
 }
 [DllImport("ntdll.dll")]static extern int NtQueryInformationProcess(IntPtr process,int type,[Out] IntPtr[] info,int size,out int returned);
 static bool FromExplorer(){
 try{
 var info=new IntPtr[6];int count;
 using(var self=Process.GetCurrentProcess()){
 if(NtQueryInformationProcess(self.Handle,0,info,IntPtr.Size*6,out count)!=0)return false;
 using(var parent=Process.GetProcessById(info[5].ToInt32()))return Same(parent.ProcessName,"explorer");}
 }catch{return false;}
 }
 void Ignore(bool add){foreach(ListViewItem row in list.SelectedItems){f.Ignore.RemoveAll(x=>Same(x,Path.GetFileName((string)row.Tag)));if(add)f.Ignore.Add(Path.GetFileName((string)row.Tag));}Save();RefreshRows();}
 void Sort(bool all){
 var files=list.Items.Cast<ListViewItem>().Where(r=>(all||r.Selected)&&r.SubItems[2].Text.Contains("\\")).Select(r=>(string)r.Tag).ToArray();
 if(files.Length==0){note.Text="Choose files with a destination first.";return;}
 if(!Ask("Move "+files.Length+" files into the previewed folders?"))return;
 var batch=new Dictionary<string,string>();string error="";
 foreach(var p in files)try{var q=MoveFile(f,p);if(q!=null)batch[q]=p;}catch(Exception e){error=e.Message;}
 if(batch.Count>0)undo=batch;RefreshRows();note.Text=batch.Count+" moved, "+(files.Length-batch.Count)+" skipped. "+error;
 }
 void Undo(){
 if(undo.Count==0||!Same(Path.GetDirectoryName(undo.Values.First()),f.Root)){note.Text="No manual batch for this folder in this session.";return;}
 if(f.Auto){MessageBox.Show("Switch automation off before restoring files.");return;}
 foreach(var pair in undo.ToArray()){File.Move(pair.Key,Unique(pair.Value));undo.Remove(pair.Key);}RefreshRows();}
 Form Dialog(string title,int h){
 var dialog=new Form{Icon=Icon,Text=title,Font=Font,ClientSize=new Size(680,h),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=BackColor};dialog.Load+=delegate{Theme(dialog);};return dialog;}
 void Automation(){
 using(var w=Dialog("Automatic sorting",265)){
 var a=new CheckBox{Text="Automatically sort this directory",Checked=f.Auto,AutoSize=true};
 var mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=205};mode.Items.AddRange(modes);mode.SelectedItem=f.Mode;
 var delay=new NumericUpDown{Minimum=3,Maximum=3600,Value=f.Delay};
 var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),FlowDirection=FlowDirection.TopDown};
 panel.Controls.Add(a);panel.Controls.Add(Lab("On arrival handles new or changed files. Timed runs include existing files."));panel.Controls.Add(mode);panel.Controls.Add(Lab("Seconds a file must remain unchanged before sorting"));panel.Controls.Add(delay);
 panel.Controls.Add(Btn("Save settings",()=>{f.Auto=a.Checked;f.Mode=mode.Text;f.Delay=(int)delay.Value;Save();w.Close();},true));w.Controls.Add(panel);w.ShowDialog(this);Page(f);}
 }

 void Rules(){
 using(var w=Dialog("Destinations and file types",490)){
 var grid=new DataGridView{Left=15,Top=55,Width=650,Height=295,BackgroundColor=Color.White,AllowUserToAddRows=true,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
 grid.Columns.Add("name","Destination folder");grid.Columns.Add("types","Extensions");grid.Columns[1].FillWeight=230;
 Action<List<string>> fill=rules=>{grid.Rows.Clear();foreach(var r in rules)grid.Rows.Add(r.Split('='));};fill(f.Rules);
 var profile=new ComboBox{Left=15,Top=365,Width=175,DropDownStyle=ComboBoxStyle.DropDownList};profile.Items.AddRange(profiles.Keys.ToArray());profile.SelectedIndex=0;
 var add=Btn("Add profile",()=>{int i=grid.Rows.Add(profile.Text,profiles[profile.Text]);grid.CurrentCell=grid[0,i];});add.Location=new Point(200,360);
 var reset=Btn("Restore default",()=>fill(Defaults()));reset.Location=new Point(355,360);
 var remove=Btn("Remove row",()=>{if(grid.CurrentRow!=null&&!grid.CurrentRow.IsNewRow)grid.Rows.RemoveAt(grid.CurrentRow.Index);});remove.Location=new Point(535,360);
 var help=Lab("Edit any row or type in the blank row. Use * for unmatched files. First matching row wins.");help.Location=new Point(15,18);
 var save=Btn(Temporary?"Apply for this sort":"Save rules",()=>{
 grid.EndEdit();var rules=new List<string>();var used=new HashSet<string>();
 foreach(DataGridViewRow row in grid.Rows)if(!row.IsNewRow){
 var name=Convert.ToString(row.Cells[0].Value).Trim();var types=Tokens(Convert.ToString(row.Cells[1].Value));
 if(!Safe(name)||name.Contains("=")||types.Length==0||types.Any(t=>t!="*"&&!Safe(t)))throw new Exception("Enter a valid folder name and space-separated extensions in each row.");
 foreach(var t in types)if(!used.Add(t))throw new Exception("Remove the duplicate extension "+t+" from one of the rows.");
 rules.Add(name+"="+string.Join(" ",types));}
 f.Rules=rules;Save();w.Close();},true);save.Location=new Point(15,425);
 w.Controls.AddRange(new Control[]{help,grid,profile,add,reset,remove,save});w.ShowDialog(this);RefreshRows();}
 }
 Sorter(string path){
 Icon=Icon.ExtractAssociatedIcon(exe);DoubleBuffered=true;Text="Sorter";Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(244,247,252);ForeColor=Color.FromArgb(27,45,75);StartPosition=FormStartPosition.CenterScreen;Size=new Size(1060,690);MinimumSize=new Size(990,510);
 if(File.Exists(Path.Combine(dir,"manual.flag"))){foreach(var x in folders)x.Auto=false;Save();MessageBox.Show("Memory limit reached. Sorting is now manual.");}Page(null);Shown+=delegate{if(path!=null&&Directory.Exists(path))OpenRoot(path,true);};
 }
 static void Install(){
 Directory.CreateDirectory(dir);var target=Path.Combine(dir,"Sorter.exe");
 if(File.Exists(target)&&Process.GetProcessesByName("Sorter").Any(p=>Same(p.MainModule.FileName,target)))throw new Exception("Close Sorter and disable automation before reinstalling.");
 File.Copy(exe,target,true);
 string paths=Environment.GetEnvironmentVariable("Path",EnvironmentVariableTarget.User)??"";
 Environment.SetEnvironmentVariable("Path",dir+";"+string.Join(";",paths.Split(';').Where(x=>!Same(x.TrimEnd('\\'),dir))),EnvironmentVariableTarget.User);
 using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\sorter.exe"))k.SetValue("",target);
 using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Classes\Directory\shell\Sorter")){k.SetValue("","Open in Sorter");using(var c=k.CreateSubKey("command"))c.SetValue("",Q(target)+" "+Q("%1"));}
 dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
 dynamic link=shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"Sorter.lnk"));link.TargetPath=target;link.Arguments="--home";link.Save();
 Process.Start(target,"--home");
 }
 static void Test(string root){
 var d=new Folder{Root=root,Rules=Defaults()};
 foreach(var item in new[]{"mp4 Video","MP3 Music","exe Program","zip Compressed","pdf Documents","png Others","xyz Others"}){
 var a=item.Split(' ');var p=Path.Combine(root,"sample."+a[0]);File.WriteAllText(p,"sample");if(Path.GetFileName(Path.GetDirectoryName(MoveFile(d,p)))!=a[1])throw new Exception(item);}
 d.Ignore.Add("hold.pdf");if(Route(d,"hold.pdf")!=null||Route(d,"a.part")!=null)throw new Exception("skip");
 d.Rules.Insert(0,"Footage=mp4");if(Route(d,"a.mp4")!="Footage")throw new Exception("custom");
 d.Auto=true;d.Delay=3;dir=root;config=Path.Combine(root,"settings.xml");
 using(var s=File.Create(config))new XmlSerializer(typeof(List<Folder>)).Serialize(s,new List<Folder>{d});
 var t=new Thread(Watch){IsBackground=true};t.Start();Thread.Sleep(1500);
 File.WriteAllText(Path.Combine(root,"new.mp4"),"test");Thread.Sleep(8500);
 if(!File.Exists(Path.Combine(root,@"Footage\new.mp4")))throw new Exception("watch");
 File.WriteAllText(Path.Combine(root,"pass"),Process.GetCurrentProcess().WorkingSet64.ToString());
 Application.EnableVisualStyles();
 using(var ui=new Sorter(null)){ui.Show();Application.DoEvents();if(ui.list.Items.Count!=1)throw new Exception("Home");ui.OpenRoot(root,false);Application.DoEvents();if(ui.f==null||ui.list.Items.Count<6)throw new Exception("Directory");ui.Close();}
 }
 [STAThread]static int Main(string[] args){
 try{
 if(args.Length==2&&args[0]=="--test"){Test(args[1]);return 0;}
 if(args.Length>0&&args[0]=="--watch"){Watch();return 0;}
 Application.EnableVisualStyles();
 if(Same(Path.GetFileName(exe),"SorterSetup.exe")){Install();return 0;}
 var path=args.Length>0?args[0]:Environment.CurrentDirectory;
 if(path=="--home"||Same(path,Application.StartupPath)||Same(path,Environment.SystemDirectory))path=null;
 Application.Run(new Sorter(path));return 0;
 }catch(Exception e){if(args.Length>0&&args[0]=="--test")File.WriteAllText(Path.Combine(args[1],"error"),e.ToString());else if(!args.Contains("--watch"))MessageBox.Show(e.Message,"Sorter");return 1;}
 }
}







using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.Win32;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;

public class Folder {
 public string Root; public string Label; public List<string> Names=new List<string>();
 public bool Auto;
 public int Delay=10;
 public string Mode="On arrival";
 public List<string> Rules=new List<string>();
 public List<string> Ignore=new List<string>();
 public override string ToString(){return Root;}
}
public class Sorter:Form {
 static string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SorterDesktop");
 static string config=Path.Combine(dir,"folders.xml");
 static string exe=Application.ExecutablePath;
 static string run=@"Software\Microsoft\Windows\CurrentVersion\Run";
 static string[] modes={"On arrival","Every 5 minutes","Every hour","Daily"};
 static int[] seconds={0,300,3600,86400};
 static Dictionary<string,string> profiles=new Dictionary<string,string>{
 {"Compressed","zip rar 7z tar gz bz2 xz tgz iso cab zst gzip lzh arj"},
 {"Documents","pdf doc docx docm odt rtf txt md xls xlsx xlsm ppt pptx pptm csv epub mobi ods odp"},
 {"Program","exe msi msix appx bat cmd ps1 sh jar apk py dll com msixbundle"},
 {"Music","mp3 wav aac ogg flac m4a opus wma aiff alac mid midi"},
 {"Video","mp4 mkv avi mov wmv flv webm m4v mpeg mpg 3gp ts vob m2ts"},
 {"Images","jpg jpeg png gif bmp svg webp tiff tif heic avif raw"},
 {"Design","psd ai eps fig blend indD xd"}};
 static List<string> Defaults(){return profiles.Take(5).Select(p=>p.Key+"="+p.Value).Concat(new[]{"Others=*"}).ToList();}
 static List<Folder> LoadFolders(){if(!File.Exists(config))return new List<Folder>();using(var s=File.OpenRead(config))return (List<Folder>)new XmlSerializer(typeof(List<Folder>)).Deserialize(s);}
 List<Folder> folders=LoadFolders();
 Folder f;
 static string Q(string x){return "\""+x+"\"";}
 static void Startup(bool on){
 using(var k=Registry.CurrentUser.CreateSubKey(run)){
 if(on)k.SetValue("SorterDesktop",Q(exe)+" --watch");else k.DeleteValue("SorterDesktop",false);}
 if(on)Process.Start(exe,"--watch");
 }
 bool Temporary {get{return f!=null&&!folders.Contains(f)&&f==temporary;}}
 Folder temporary;
 void Save(){
 if(Temporary)return;
 Directory.CreateDirectory(dir);
 var temp=config+Guid.NewGuid();
 using(var s=File.Create(temp))new XmlSerializer(typeof(List<Folder>)).Serialize(s,folders);
 if(File.Exists(config))File.Replace(temp,config,null);else File.Move(temp,config);
 File.Delete(Path.Combine(dir,"manual.flag"));Startup(folders.Any(x=>x.Auto));
 }
 static bool Same(string a,string b){return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
 static string[] Tokens(string x){return x.ToLowerInvariant().Split(new[]{' ',',',';', '\r','\n','\t'},StringSplitOptions.RemoveEmptyEntries).Select(t=>t.TrimStart('.')).Where(t=>t!="").Distinct().ToArray();}
 static bool Safe(string n){return n.Length>0&&n==n.Trim()&&!n.EndsWith(".")&&n.IndexOfAny(Path.GetInvalidFileNameChars())<0&&!System.Text.RegularExpressions.Regex.IsMatch(n,@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase);}
 static string Route(Folder d,string p){
 string n=Path.GetFileName(p),ext=Path.GetExtension(n).TrimStart('.').ToLowerInvariant(),fallback=null;
 if(d.Ignore.Any(i=>Same(i,n))||Same(n,"desktop.ini")||Same(n,"thumbs.db")||n.StartsWith("~$")||n.StartsWith(".sorter")||" crdownload partial part download tmp idman !ut opdownload !qb ".Contains(" "+ext+" "))return null;
 foreach(var r in d.Rules){var a=r.Split('=');var t=Tokens(a[1]);if(t.Contains(ext))return a[0];if(t.Contains("*"))fallback=a[0];}
 return fallback;
 }
 static string Unique(string p){string q=p;for(int i=1;File.Exists(q)||Directory.Exists(q);i++)q=Path.Combine(Path.GetDirectoryName(p),Path.GetFileNameWithoutExtension(p)+" ("+i+")"+Path.GetExtension(p));return q;}
 static long Stamp(string p){var info=new FileInfo(p);return info.LastWriteTimeUtc.Ticks^info.Length;}
 static string MoveFile(Folder d,string p){
 var dest=Route(d,p);
 if(dest==null||!Safe(dest)||!Same(Path.GetDirectoryName(p),d.Root)||Same(p,exe)||!File.Exists(p))return null;
 if((File.GetAttributes(p)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))!=0)return null;
 var sub=Path.Combine(d.Root,dest);
 Directory.CreateDirectory(sub);
 if((File.GetAttributes(sub)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked destination skipped");
 using(File.Open(p,FileMode.Open,FileAccess.Read,FileShare.None)){}
 var q=Unique(Path.Combine(sub,Path.GetFileName(p)));
 File.Move(p,q);return q;
 }
 static void Watch(){
 bool owns;
 using(var m=new Mutex(true,@"Local\SorterDesktopWatch"+(config.EndsWith("settings.xml")?"Test":""),out owns)){
 if(!owns)return;
 var pending=new Dictionary<string,Tuple<long,DateTime>>(StringComparer.OrdinalIgnoreCase);
 var due=new Dictionary<string,DateTime>();
 var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 var listeners=new List<FileSystemWatcher>();
 var wake=new AutoResetEvent(false);
 bool busy=true;
 DateTime nextScan=DateTime.MinValue;
 DateTime version=DateTime.MinValue;
 List<Folder> ds=new List<Folder>();
 while(true){
 try{
 var v=File.GetLastWriteTimeUtc(config);
 if(v!=version){
 ds=LoadFolders().Where(d=>d.Auto).ToList();if(ds.Count==0)return;version=v;due.Clear();
 foreach(var l in listeners)l.Dispose();listeners.Clear();
 foreach(var d in ds)try{
 var l=new FileSystemWatcher(d.Root);
 l.Created+=delegate{wake.Set();};l.Changed+=delegate{wake.Set();};l.Renamed+=delegate{wake.Set();};l.Deleted+=delegate{wake.Set();};l.Error+=delegate{wake.Set();};
 l.EnableRaisingEvents=true;listeners.Add(l);
 }catch(Exception){}
 busy=true;
 }
 if(!busy&&DateTime.UtcNow<nextScan&&!due.Any(x=>x.Value!=DateTime.MaxValue&&DateTime.UtcNow>=x.Value)){busy=wake.WaitOne(3000);continue;}
 busy=false;nextScan=DateTime.UtcNow.AddMinutes(2);
 var now=DateTime.UtcNow;
 var live=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 foreach(var d in ds)try{
 int interval=seconds[Array.IndexOf(modes,d.Mode)];
 if(!due.ContainsKey(d.Root))due[d.Root]=now.AddSeconds(interval);
 bool ready=interval==0||now>=due[d.Root];
 if(ready)due[d.Root]=interval==0?DateTime.MaxValue:now.AddSeconds(interval);
 foreach(var p in Directory.EnumerateFiles(d.Root))try{
 live.Add(p);
 long stamp=Stamp(p);
 Tuple<long,DateTime> old;
 if(!pending.TryGetValue(p,out old)||old.Item1!=stamp){
 pending[p]=Tuple.Create(stamp,now);
 if(interval==0&&!seen.Contains(d.Root))pending[p]=Tuple.Create(stamp,DateTime.MaxValue);
 else if(interval==0)busy=true;
 continue;}
 if(ready&&old.Item2!=DateTime.MaxValue&&(now-old.Item2).TotalSeconds<d.Delay)busy=true;
 if(ready&&(now-old.Item2).TotalSeconds>=d.Delay&&Route(d,p)!=null)MoveFile(d,p);
 }catch(IOException){}catch(UnauthorizedAccessException){}
 seen.Add(d.Root);
 }catch(Exception){}
 foreach(var p in pending.Keys.Where(p=>!live.Contains(p)).ToList())pending.Remove(p);
 using(var proc=Process.GetCurrentProcess())if(!config.EndsWith("settings.xml")&&proc.WorkingSet64>50L*1024*1024){
 File.WriteAllText(Path.Combine(dir,"manual.flag"),"Memory limit reached");
 using(var k=Registry.CurrentUser.CreateSubKey(run))k.DeleteValue("SorterDesktop",false);
 return;}
 }catch(Exception){}
 if(wake.WaitOne(3000))busy=true;
 }
 }}


 sealed class SmoothList:ListView {
 public SmoothList(){DoubleBuffered=true;}
 bool fitting,queued;
 int previous;
 public void Fit(){
 if(fitting||IsDisposed||!IsHandleCreated||Columns.Count<2)return;
 int width=ClientSize.Width;
 if(width<400)return;
 fitting=true;
 BeginUpdate();
 try{
 int last=Columns.Count-1,remaining=width;
 for(int i=0;i<last;i++){
 int desired=previous==0?width*(last==3?new[]{25,40,19}[i]:new[]{42,15}[i])/100:Columns[i].Width;
 int actual=Math.Min(desired,remaining-130-(last-i-1)*80);
 if(Columns[i].Width!=actual)Columns[i].Width=actual;
 remaining-=actual;
 }
 if(Columns[last].Width!=remaining)Columns[last].Width=remaining;
 previous=width;
 }finally{EndUpdate();fitting=false;}
 }
 void Schedule(){
 if(queued||fitting||!IsHandleCreated||IsDisposed)return;
 queued=true;BeginInvoke((Action)(()=>{queued=false;Fit();}));
 }
 protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);Schedule();}
 protected override void OnColumnWidthChanging(ColumnWidthChangingEventArgs e){
 base.OnColumnWidthChanging(e);if(fitting||previous==0)return;
 int last=Columns.Count-1;
 int available=ClientSize.Width-130;
 for(int i=0;i<last;i++)if(i!=e.ColumnIndex)available-=Columns[i].Width;
 int size=e.ColumnIndex==last?Columns[last].Width:Math.Max(80,Math.Min(available,e.NewWidth));
 if(size!=e.NewWidth){e.Cancel=true;e.NewWidth=size;}
 }
 protected override void OnColumnWidthChanged(ColumnWidthChangedEventArgs e){base.OnColumnWidthChanged(e);Schedule();}
 }
 SmoothList list;
 Label note;
 TextBox filter;
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]
 static extern IntPtr SendMessageW(IntPtr hwnd,int message,IntPtr param,string text);
 Dictionary<string,string> undo=new Dictionary<string,string>();
 Color blue=Color.FromArgb(30,83,181);
 FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoScroll=false,Margin=Padding.Empty};}
 Button Btn(string text,Action fn,bool primary=false){
 var b=new Button{Text=text,AutoSize=true,Height=35,Padding=new Padding(7,4,7,4),FlatStyle=FlatStyle.Flat,BackColor=primary?blue:Color.White,ForeColor=primary?Color.White:blue};
 b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=primary?blue:Color.LightSteelBlue;b.Click+=delegate{try{fn();}catch(Exception e){MessageBox.Show(e.Message,"Sorter");}};return b;}
 Label Lab(string s){return new Label{Text=s,AutoSize=true,Margin=new Padding(6,10,6,6)};}

 bool dark=File.Exists(Path.Combine(dir,"dark"));
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr handle,int attr,ref int value,int size);
 void Theme(Form w){
 int flag=dark?1:0;DwmSetWindowAttribute(w.Handle,20,ref flag,4);
 w.BackColor=dark?Color.FromArgb(29,29,31):Color.FromArgb(244,247,252);
 w.ForeColor=dark?Color.WhiteSmoke:Color.FromArgb(27,45,75);
 if(dark)PaintDark(w);
 }
 void PaintDark(Control parent){
 var surface=Color.FromArgb(43,43,46);
 foreach(Control c in parent.Controls){
 var grid=c as DataGridView;
 if(grid!=null){
 grid.EnableHeadersVisualStyles=false;grid.BackgroundColor=surface;
 foreach(var style in new[]{grid.DefaultCellStyle,grid.ColumnHeadersDefaultCellStyle,grid.RowHeadersDefaultCellStyle}){style.BackColor=surface;style.ForeColor=Color.WhiteSmoke;style.SelectionBackColor=Color.DimGray;style.SelectionForeColor=Color.White;}
 grid.GridColor=Color.FromArgb(71,71,74);continue;}
 if(c is Button){var b=(Button)c;bool primary=b.BackColor==blue;b.BackColor=primary?Color.White:surface;b.ForeColor=primary?Color.Black:Color.White;b.FlatAppearance.MouseOverBackColor=primary?Color.Gainsboro:Color.FromArgb(61,61,64);b.FlatAppearance.BorderColor=Color.FromArgb(71,71,74);}
 else if(c is ListView||c is TextBox||c is ComboBox||c is NumericUpDown){c.BackColor=surface;c.ForeColor=Color.WhiteSmoke;}
 else {c.BackColor=parent.BackColor;c.ForeColor=Color.WhiteSmoke;}
 PaintDark(c);
 }}

 string ShortName(Folder d){return string.IsNullOrEmpty(d.Label)?Path.GetFileName(d.Root):d.Label;}
 void NameItem(bool directory){
 if(!directory&&list.SelectedItems.Count!=1){note.Text="Select one item to give it a display name.";return;}
 string path=directory?f.Root:(string)list.SelectedItems[0].Tag;
 string prefix=Path.GetFileName(path)+"|";
 var entry=f.Names.Find(x=>x.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
 using(var w=Dialog("Display name",230)){
 var original=new TextBox{ReadOnly=true,Text=path,Left=20,Top=20,Width=640};
 var input=new TextBox{Left=20,Top=95,Width=640,MaxLength=70,Text=directory?f.Label:entry==null?"":entry.Substring(prefix.Length)};
 var hint=Lab("Short name in Sorter only. Leave blank to restore the original name.");hint.Location=new Point(18,62);
 var ok=Btn("Apply name",()=>{var value=input.Text.Trim();if(directory)f.Label=value;else{if(entry!=null)f.Names.Remove(entry);if(value!="")f.Names.Add(prefix+value);}Save();w.Close();},true);
 ok.Location=new Point(20,150);w.AcceptButton=ok;w.Controls.AddRange(new Control[]{original,hint,input,ok});w.Shown+=delegate{input.Focus();input.SelectAll();};
 w.ShowDialog(this);var query=filter.Text;Page(f);filter.Text=query;}
 }
 void Page(Folder d){
 f=d;SuspendLayout();while(Controls.Count>0)Controls[0].Dispose();
 var box=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=5,ColumnCount=1,Padding=new Padding(22)};
 foreach(int h in new[]{60,54,0,52,36})box.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
 box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Controls.Add(box);
 var head=Bar();head.Controls.Add(new PictureBox{Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Size=new Size(36,36),Margin=new Padding(2,4,12,0)});var toggle=Btn("",()=>{Directory.CreateDirectory(dir);var p=Path.Combine(dir,"dark");if(dark)File.Delete(p);else File.WriteAllText(p,"1");dark=!dark;var query=filter.Text;var selected=list.SelectedItems.Cast<ListViewItem>().Select(i=>i.Tag).ToList();Page(d);filter.Text=query;foreach(ListViewItem row in list.Items)row.Selected=selected.Contains(row.Tag);});var tools=Bar();var foot=Bar();
 list=new SmoothList{Dock=DockStyle.Fill,FullRowSelect=true,View=View.Details,BorderStyle=BorderStyle.None,HideSelection=false,ShowItemToolTips=true};
 note=Lab("");note.Dock=DockStyle.Fill;
 
 var top=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
 toggle.AutoSize=false;toggle.Size=new Size(42,42);toggle.Padding=Padding.Empty;
 toggle.AccessibleName=dark?"Light mode":"Dark mode";toggle.Anchor=AnchorStyles.Right|AnchorStyles.Top;
 toggle.Location=new Point(top.Width-44,3);
 toggle.Paint+=delegate(object sender,PaintEventArgs e){
 var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 using(var pen=new Pen(toggle.ForeColor,1.7f)){
 if(dark){g.DrawEllipse(pen,15,15,11,11);for(int i=0;i<8;i++){double a=i*Math.PI/4;float x=(float)Math.Cos(a),y=(float)Math.Sin(a);g.DrawLine(pen,20.5f+x*8,20.5f+y*8,20.5f+x*11,20.5f+y*11);}}
 else {g.DrawArc(pen,10,10,21,21,18,235);g.DrawBezier(pen,17,10,12,23,24,27,30,24);}
 }};
 top.Padding=new Padding(0,0,52,0);top.Controls.Add(head);top.Controls.Add(toggle);box.Controls.Add(top,0,0);box.Controls.Add(tools,0,1);box.Controls.Add(list,0,2);box.Controls.Add(foot,0,3);box.Controls.Add(note,0,4);
 if(d!=null)head.Controls.Add(Btn(Temporary?"Done":"<  Directories",()=>{if(Temporary){temporary=null;undo.Clear();}Page(null);}));
 if(Temporary)head.Controls.Add(Lab("SORT ONCE"));
 var title=Lab(d==null?"Your directories":ShortName(d));title.Font=new Font("Segoe UI",16,FontStyle.Bold);title.AutoSize=false;title.AutoEllipsis=true;title.Size=new Size(295,40);head.Controls.Add(title);if(d!=null&&!Temporary)head.Controls.Add(Btn("Name directory",()=>NameItem(true)));
 filter=new TextBox{Width=152,Margin=new Padding(4,8,8,3),AccessibleName="Search"};
 filter.HandleCreated+=delegate(object sender,EventArgs e){SendMessageW(((TextBox)sender).Handle,0x1501,new IntPtr(1),"Search");};
 filter.TextChanged+=delegate{RefreshRows();};
 if(d==null){
 list.Columns.Add("Directory",220);list.Columns.Add("Path",360);list.Columns.Add("Automation",190);list.Columns.Add("Destinations",130);
 tools.Controls.Add(Btn("+ Add directory",()=>{using(var picker=new FolderBrowserDialog())if(picker.ShowDialog()==DialogResult.OK)OpenRoot(picker.SelectedPath,false);},true));
 tools.Controls.Add(Lab("Find"));tools.Controls.Add(filter);
 foot.Controls.Add(Lab("Double-click a directory to review files, sorting rules and automation."));
 list.ItemActivate+=delegate{if(list.SelectedItems.Count>0)Page((Folder)list.SelectedItems[0].Tag);};list.Activation=ItemActivation.Standard;
 }else{
 list.Columns.Add("Name",376);list.Columns.Add("Type",125);list.Columns.Add("Destination / status",340);
 tools.Controls.Add(Btn(Temporary?"One-time rules":"Sorting rules",Rules));
 if(!Temporary)tools.Controls.Add(Btn(d.Auto?"Automatic: "+d.Mode:"Automation off",Automation));
 else tools.Controls.Add(Lab("Temporary settings"));
 tools.Controls.Add(Btn("Refresh",RefreshRows));tools.Controls.Add(Btn("Open folder",()=>Process.Start(d.Root)));
 if(!Temporary)tools.Controls.Add(Btn("Untrack",()=>{if(Ask("Stop tracking this directory and remove its settings? Files stay in place.")){folders.Remove(d);Save();Page(null);}}));
 tools.Controls.Add(filter);
 foot.Controls.Add(Btn("Sort selected",()=>Sort(false),true));foot.Controls.Add(Btn("Sort all visible",()=>Sort(true)));
 foot.Controls.Add(Btn("Ignore selected",()=>Ignore(true)));foot.Controls.Add(Btn("Include selected",()=>Ignore(false)));
 foot.Controls.Add(Btn("Undo manual sort",Undo));foot.Controls.Add(Btn("Display name",()=>NameItem(false)));
 list.DoubleClick+=delegate{foreach(ListViewItem row in list.SelectedItems){var p=(string)row.Tag;if(Directory.Exists(p))Process.Start(p);break;}};
 }
 if(dark){list.OwnerDraw=true;list.DrawColumnHeader+=delegate(object sender,DrawListViewColumnHeaderEventArgs e){using(var header=new SolidBrush(Color.FromArgb(54,54,58)))e.Graphics.FillRectangle(header,e.Bounds);TextRenderer.DrawText(e.Graphics,e.Header.Text,Font,Rectangle.Inflate(e.Bounds,-8,0),Color.White,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);};list.DrawSubItem+=delegate(object sender,DrawListViewSubItemEventArgs e){using(var bg=new SolidBrush(e.Item.Selected?Color.FromArgb(76,76,81):e.ItemIndex%2==0?Color.FromArgb(38,38,41):Color.FromArgb(42,42,45)))e.Graphics.FillRectangle(bg,e.Bounds);TextRenderer.DrawText(e.Graphics,e.SubItem.Text,Font,Rectangle.Inflate(e.Bounds,-8,0),e.Item.Selected?Color.White:e.Item.ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);};}
 var spacing=new ImageList{ImageSize=new Size(1,35)};
 list.SmallImageList=spacing;list.Disposed+=delegate{spacing.Dispose();};

 Theme(this);toggle.FlatAppearance.BorderSize=0;RefreshRows();ResumeLayout(true);list.Fit();
 if(SystemInformation.IsMenuAnimationEnabled){
 var timer=new System.Windows.Forms.Timer{Interval=16};var clock=Stopwatch.StartNew();
 var end=title.ForeColor;var start=title.BackColor;
 box.Disposed+=delegate{timer.Dispose();};
 timer.Tick+=delegate{double t=Math.Pow(1-Math.Min(1,clock.ElapsedMilliseconds/160.0),3);title.ForeColor=Color.FromArgb((int)(end.R+(start.R-end.R)*t),(int)(end.G+(start.G-end.G)*t),(int)(end.B+(start.B-end.B)*t));if(t<=0)timer.Dispose();};timer.Start();}
 }
 void RefreshRows(){
 list.BeginUpdate();list.Items.Clear();
 try{
 if(f==null){
 foreach(var d in folders)if((ShortName(d)+" "+d.Root).IndexOf(filter.Text,StringComparison.OrdinalIgnoreCase)>=0)list.Items.Add(new ListViewItem(new[]{ShortName(d),d.Root,d.Auto?d.Mode:"Manual",d.Rules.Count.ToString()}){Tag=d,ToolTipText=d.Root});
 note.Text=folders.Count==0?"Start by adding a folder. Automatic sorting is off by default.":folders.Count+" tracked directories";
 }else{
 foreach(var p in Directory.EnumerateFileSystemEntries(f.Root).OrderBy(x=>x)){
 var n=Path.GetFileName(p);var alias=f.Names.Find(x=>x.StartsWith(n+"|",StringComparison.OrdinalIgnoreCase));var display=alias==null?n:alias.Substring(n.Length+1);if((display+" "+n).IndexOf(filter.Text,StringComparison.OrdinalIgnoreCase)<0)continue;
 bool folder=Directory.Exists(p);string cat=Route(f,p);
 string status=f.Ignore.Any(x=>Same(x,n))?"Ignored":folder?"Folder stays in place":cat==null?"Skipped":(File.GetAttributes(p)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))!=0?"Protected":Path.GetFileName(Path.GetDirectoryName(Unique(Path.Combine(f.Root,cat,n))))+@"\"+Path.GetFileName(Unique(Path.Combine(f.Root,cat,n)));
 list.Items.Add(new ListViewItem(new[]{display,folder?"Folder":Path.GetExtension(n),status}){Tag=p,ToolTipText=p,ForeColor=status.Contains("\\")?(dark?Color.White:blue):(dark?Color.Silver:Color.DimGray)});
 }
 note.Text=list.Items.Count+" items   •   Ctrl or Shift selects multiple items. Subfolders are never scanned.";
 }
 }catch(Exception e){note.Text=e.Message;}finally{list.EndUpdate();list.Fit();}
 }
 bool Ask(string s){return MessageBox.Show(s,"Sorter",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;}
 void OpenRoot(string root,bool prompt){
 var path=new DirectoryInfo(root).FullName;
 var existing=folders.Find(x=>Same(x.Root,path));
 if(existing!=null){Page(existing);return;}
 if(Directory.GetParent(path)==null||new[]{Environment.SystemDirectory,Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),dir,Application.StartupPath}.Any(x=>x!=""&&(path+"\\").StartsWith(x+"\\",StringComparison.OrdinalIgnoreCase))){MessageBox.Show("Choose a personal folder outside system and application directories.");return;}
 var d=new Folder{Root=path,Rules=Defaults()};
 if(prompt){
 using(var w=Dialog("Add this directory to Sorter?",235)){
 var heading=Lab("How would you like to sort this folder?");heading.Location=new Point(20,16);heading.Font=new Font(Font,FontStyle.Bold);
 var location=new TextBox{Text=path,ReadOnly=true,Left=20,Top=50,Width=635};
 var hint=Lab("Sort once opens a preview. The folder and its settings will stay out of your list.");hint.Location=new Point(20,99);
 var actions=Bar();actions.Dock=DockStyle.Bottom;actions.Height=75;actions.Padding=new Padding(16,5,0,0);
 var cancel=Btn("Cancel",()=>w.Close());w.CancelButton=cancel;
 if(FromExplorer())actions.Controls.Add(Btn("Sort once",()=>w.DialogResult=DialogResult.Retry,true));
 else hint.Text="Add this folder to save its sorting rules and automation settings.";
 actions.Controls.Add(Btn("Add to Sorter list",()=>w.DialogResult=DialogResult.OK));actions.Controls.Add(cancel);
 w.Controls.AddRange(new Control[]{heading,location,hint,actions});
 var choice=w.ShowDialog(this);
 if(choice==DialogResult.Retry){temporary=d;Page(d);return;}
 if(choice!=DialogResult.OK)return;
 }}
 folders.Add(d);Save();Page(d);
 }
 [DllImport("ntdll.dll")]static extern int NtQueryInformationProcess(IntPtr process,int type,[Out] IntPtr[] info,int size,out int returned);
 static bool FromExplorer(){
 try{
 var info=new IntPtr[6];int count;
 using(var self=Process.GetCurrentProcess()){
 if(NtQueryInformationProcess(self.Handle,0,info,IntPtr.Size*6,out count)!=0)return false;
 using(var parent=Process.GetProcessById(info[5].ToInt32()))return Same(parent.ProcessName,"explorer");}
 }catch{return false;}
 }
 void Ignore(bool add){foreach(ListViewItem row in list.SelectedItems){f.Ignore.RemoveAll(x=>Same(x,Path.GetFileName((string)row.Tag)));if(add)f.Ignore.Add(Path.GetFileName((string)row.Tag));}Save();RefreshRows();}
 void Sort(bool all){
 var files=list.Items.Cast<ListViewItem>().Where(r=>(all||r.Selected)&&r.SubItems[2].Text.Contains("\\")).Select(r=>(string)r.Tag).ToArray();
 if(files.Length==0){note.Text="Choose files with a destination first.";return;}
 if(!Ask("Move "+files.Length+" files into the previewed folders?"))return;
 var batch=new Dictionary<string,string>();string error="";
 foreach(var p in files)try{var q=MoveFile(f,p);if(q!=null)batch[q]=p;}catch(Exception e){error=e.Message;}
 if(batch.Count>0)undo=batch;RefreshRows();note.Text=batch.Count+" moved, "+(files.Length-batch.Count)+" skipped. "+error;
 }
 void Undo(){
 if(undo.Count==0||!Same(Path.GetDirectoryName(undo.Values.First()),f.Root)){note.Text="No manual batch for this folder in this session.";return;}
 if(f.Auto){MessageBox.Show("Switch automation off before restoring files.");return;}
 foreach(var pair in undo.ToArray()){File.Move(pair.Key,Unique(pair.Value));undo.Remove(pair.Key);}RefreshRows();}
 Form Dialog(string title,int h){
 var dialog=new Form{Icon=Icon,Text=title,Font=Font,ClientSize=new Size(680,h),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=BackColor};dialog.Load+=delegate{Theme(dialog);};return dialog;}
 void Automation(){
 using(var w=Dialog("Automatic sorting",265)){
 var a=new CheckBox{Text="Automatically sort this directory",Checked=f.Auto,AutoSize=true};
 var mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=205};mode.Items.AddRange(modes);mode.SelectedItem=f.Mode;
 var delay=new NumericUpDown{Minimum=3,Maximum=3600,Value=f.Delay};
 var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),FlowDirection=FlowDirection.TopDown};
 panel.Controls.Add(a);panel.Controls.Add(Lab("On arrival handles new or changed files. Timed runs include existing files."));panel.Controls.Add(mode);panel.Controls.Add(Lab("Seconds a file must remain unchanged before sorting"));panel.Controls.Add(delay);
 panel.Controls.Add(Btn("Save settings",()=>{f.Auto=a.Checked;f.Mode=mode.Text;f.Delay=(int)delay.Value;Save();w.Close();},true));w.Controls.Add(panel);w.ShowDialog(this);Page(f);}
 }

 void Rules(){
 using(var w=Dialog("Destinations and file types",490)){
 var grid=new DataGridView{Left=15,Top=55,Width=650,Height=295,BackgroundColor=Color.White,AllowUserToAddRows=true,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
 grid.Columns.Add("name","Destination folder");grid.Columns.Add("types","Extensions");grid.Columns[1].FillWeight=230;
 Action<List<string>> fill=rules=>{grid.Rows.Clear();foreach(var r in rules)grid.Rows.Add(r.Split('='));};fill(f.Rules);
 var profile=new ComboBox{Left=15,Top=365,Width=175,DropDownStyle=ComboBoxStyle.DropDownList};profile.Items.AddRange(profiles.Keys.ToArray());profile.SelectedIndex=0;
 var add=Btn("Add profile",()=>{int i=grid.Rows.Add(profile.Text,profiles[profile.Text]);grid.CurrentCell=grid[0,i];});add.Location=new Point(200,360);
 var reset=Btn("Restore default",()=>fill(Defaults()));reset.Location=new Point(355,360);
 var remove=Btn("Remove row",()=>{if(grid.CurrentRow!=null&&!grid.CurrentRow.IsNewRow)grid.Rows.RemoveAt(grid.CurrentRow.Index);});remove.Location=new Point(535,360);
 var help=Lab("Edit any row or type in the blank row. Use * for unmatched files. First matching row wins.");help.Location=new Point(15,18);
 var save=Btn(Temporary?"Apply for this sort":"Save rules",()=>{
 grid.EndEdit();var rules=new List<string>();var used=new HashSet<string>();
 foreach(DataGridViewRow row in grid.Rows)if(!row.IsNewRow){
 var name=Convert.ToString(row.Cells[0].Value).Trim();var types=Tokens(Convert.ToString(row.Cells[1].Value));
 if(!Safe(name)||name.Contains("=")||types.Length==0||types.Any(t=>t!="*"&&!Safe(t)))throw new Exception("Enter a valid folder name and space-separated extensions in each row.");
 foreach(var t in types)if(!used.Add(t))throw new Exception("Remove the duplicate extension "+t+" from one of the rows.");
 rules.Add(name+"="+string.Join(" ",types));}
 f.Rules=rules;Save();w.Close();},true);save.Location=new Point(15,425);
 w.Controls.AddRange(new Control[]{help,grid,profile,add,reset,remove,save});w.ShowDialog(this);RefreshRows();}
 }
 Sorter(string path){
 Icon=Icon.ExtractAssociatedIcon(exe);DoubleBuffered=true;Text="Sorter";Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(244,247,252);ForeColor=Color.FromArgb(27,45,75);StartPosition=FormStartPosition.CenterScreen;Size=new Size(1060,690);MinimumSize=new Size(990,510);
 if(File.Exists(Path.Combine(dir,"manual.flag"))){foreach(var x in folders)x.Auto=false;Save();MessageBox.Show("Memory limit reached. Sorting is now manual.");}Page(null);Shown+=delegate{if(path!=null&&Directory.Exists(path))OpenRoot(path,true);};
 }
 static void Install(){
 Directory.CreateDirectory(dir);var target=Path.Combine(dir,"Sorter.exe");
 if(File.Exists(target)&&Process.GetProcessesByName("Sorter").Any(p=>Same(p.MainModule.FileName,target)))throw new Exception("Close Sorter and disable automation before reinstalling.");
 File.Copy(exe,target,true);
 string paths=Environment.GetEnvironmentVariable("Path",EnvironmentVariableTarget.User)??"";
 Environment.SetEnvironmentVariable("Path",dir+";"+string.Join(";",paths.Split(';').Where(x=>!Same(x.TrimEnd('\\'),dir))),EnvironmentVariableTarget.User);
 using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\sorter.exe"))k.SetValue("",target);
 using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Classes\Directory\shell\Sorter")){k.SetValue("","Open in Sorter");using(var c=k.CreateSubKey("command"))c.SetValue("",Q(target)+" "+Q("%1"));}
 dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
 dynamic link=shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"Sorter.lnk"));link.TargetPath=target;link.Arguments="--home";link.Save();
 Process.Start(target,"--home");
 }
 static void Test(string root){
 var d=new Folder{Root=root,Rules=Defaults()};
 foreach(var item in new[]{"mp4 Video","MP3 Music","exe Program","zip Compressed","pdf Documents","png Others","xyz Others"}){
 var a=item.Split(' ');var p=Path.Combine(root,"sample."+a[0]);File.WriteAllText(p,"sample");if(Path.GetFileName(Path.GetDirectoryName(MoveFile(d,p)))!=a[1])throw new Exception(item);}
 d.Ignore.Add("hold.pdf");if(Route(d,"hold.pdf")!=null||Route(d,"a.part")!=null)throw new Exception("skip");
 d.Rules.Insert(0,"Footage=mp4");if(Route(d,"a.mp4")!="Footage")throw new Exception("custom");
 d.Auto=true;d.Delay=3;dir=root;config=Path.Combine(root,"settings.xml");
 using(var s=File.Create(config))new XmlSerializer(typeof(List<Folder>)).Serialize(s,new List<Folder>{d});
 var t=new Thread(Watch){IsBackground=true};t.Start();Thread.Sleep(1500);
 File.WriteAllText(Path.Combine(root,"new.mp4"),"test");Thread.Sleep(8500);
 if(!File.Exists(Path.Combine(root,@"Footage\new.mp4")))throw new Exception("watch");
 File.WriteAllText(Path.Combine(root,"pass"),Process.GetCurrentProcess().WorkingSet64.ToString());
 Application.EnableVisualStyles();
 using(var ui=new Sorter(null)){ui.Show();Application.DoEvents();if(ui.list.Items.Count!=1)throw new Exception("Home");ui.OpenRoot(root,false);Application.DoEvents();if(ui.f==null||ui.list.Items.Count<6)throw new Exception("Directory");ui.Close();}
 }
 [STAThread]static int Main(string[] args){
 try{
 if(args.Length==2&&args[0]=="--test"){Test(args[1]);return 0;}
 if(args.Length>0&&args[0]=="--watch"){Watch();return 0;}
 Application.EnableVisualStyles();
 if(Same(Path.GetFileName(exe),"SorterSetup.exe")){Install();return 0;}
 var path=args.Length>0?args[0]:Environment.CurrentDirectory;
 if(path=="--home"||Same(path,Application.StartupPath)||Same(path,Environment.SystemDirectory))path=null;
 Application.Run(new Sorter(path));return 0;
 }catch(Exception e){if(args.Length>0&&args[0]=="--test")File.WriteAllText(Path.Combine(args[1],"error"),e.ToString());else if(!args.Contains("--watch"))MessageBox.Show(e.Message,"Sorter");return 1;}
 }
}






