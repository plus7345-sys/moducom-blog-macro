using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Linq;

namespace ModuBlog {
    public sealed class ChromeTarget {
        public IntPtr Handle; public string Title;
        public override string ToString() { return Title; }
    }
    public static class Desktop {
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; public int Width { get{return Right-Left;} } public int Height { get{return Bottom-Top;} } }
        [StructLayout(LayoutKind.Sequential)] public struct Point { public int X,Y; }
        [StructLayout(LayoutKind.Sequential)] struct Input { public uint type; public Union data; }
        [StructLayout(LayoutKind.Explicit)] struct Union { [FieldOffset(0)] public MouseInput mouse; [FieldOffset(0)] public KeyboardInput keyboard; }
        [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int dx,dy; public uint mouseData,dwFlags,time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KeyboardInput { public ushort vk,scan; public uint flags,time; public UIntPtr extra; }
        delegate bool EnumProc(IntPtr window, IntPtr extra);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr param);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int length);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window,out Rect rect);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr window);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from,uint to,bool attach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] static extern uint SendInput(uint count,Input[] inputs,int size);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format,IntPtr memory);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string format);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags,UIntPtr size);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr memory);
        public static string Title(IntPtr h) { var s=new StringBuilder(2048);GetWindowText(h,s,s.Capacity);return s.ToString(); }
        public static List<ChromeTarget> Windows() {
            var list=new List<ChromeTarget>();
            EnumWindows(delegate(IntPtr h,IntPtr unused) {
                if(!IsWindowVisible(h))return true;
                uint pid;GetWindowThreadProcessId(h,out pid);
                try { if(Process.GetProcessById((int)pid).ProcessName.Equals("chrome",StringComparison.OrdinalIgnoreCase)) {
                    string title=Title(h);if(title.EndsWith("Chrome",StringComparison.OrdinalIgnoreCase))list.Add(new ChromeTarget{Handle=h,Title=title});
                }}catch{}
                return true;
            },IntPtr.Zero);return list;
        }
        public static string Address(IntPtr h) {
            var root=AutomationElement.FromHandle(h);
            // Read only the visible browser address field; never inspect login or passwords.
            var address=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"view_1012"));
            object value;
            if(address==null || !address.TryGetCurrentPattern(ValuePattern.Pattern,out value))return "";
            return ((ValuePattern)value).Current.Value ?? "";
        }
        public static bool HasText(IntPtr h,string text) {
            var root=AutomationElement.FromHandle(h);
            return root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,text))!=null;
        }
        static string ReadElementText(AutomationElement el) {
            try {
                string n = el.Current.Name;
                if (!String.IsNullOrEmpty(n)) return n;
            } catch {}
            try {
                object valObj;
                if (el.TryGetCurrentPattern(ValuePattern.Pattern, out valObj)) {
                    string v = ((ValuePattern)valObj).Current.Value;
                    if (!String.IsNullOrEmpty(v)) return v;
                }
            } catch {}
            try {
                object txtObj;
                if (el.TryGetCurrentPattern(TextPattern.Pattern, out txtObj)) {
                    string t = ((TextPattern)txtObj).DocumentRange.GetText(512);
                    if (!String.IsNullOrEmpty(t)) return t;
                }
            } catch {}
            return "";
        }
        public static bool HasPrefix(IntPtr h,string text) {
            string key = AutoRules.NormalizeForCompare(text);
            if (key.Length == 0) return false;
            var root=AutomationElement.FromHandle(h);
            var types=new[]{ControlType.Text,ControlType.Edit,ControlType.Document,ControlType.Group};
            var sbAll = new StringBuilder();
            for(int t=0;t<types.Length;t++){
                var elements=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,types[t]));
                for(int i=0;i<elements.Count;i++) {
                    string raw=ReadElementText(elements[i]);
                    if(raw.Length==0)continue;
                    string norm=AutoRules.NormalizeForCompare(raw);
                    if(norm.Contains(key))return true;
                    if(types[t]==ControlType.Text&&norm.Length<=120){sbAll.Append(norm);}
                }
            }
            if(sbAll.Length>0 && sbAll.ToString().Contains(key))return true;
            return false;
        }
        public static bool HasNormalizedText(IntPtr h,string text,int minKeyLen) {
            string fullKey = AutoRules.NormalizeForCompare(text);
            if (fullKey.Length == 0) return false;
            string shortKey = fullKey.Length > minKeyLen ? fullKey.Substring(0, minKeyLen) : fullKey;
            return HasPrefix(h, shortKey);
        }
        public static int ImageCount(IntPtr h) {
            return AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Image)).Count;
        }
        static bool IsUsableElement(AutomationElement e) {
            if(e==null)return false;
            try{
                var c=e.Current;
                return !c.IsOffscreen&&c.IsEnabled&&!c.BoundingRectangle.IsEmpty&&c.BoundingRectangle.Width>2&&c.BoundingRectangle.Height>2&&c.AutomationId!="view_1012";
            }catch{return false;}
        }
        public static void ClickElement(IntPtr h,AutomationElement e) {
            if(GetForegroundWindow()!=h)throw new Exception("다른 창이 선택돼 동작을 멈췄습니다.");
            if(!IsUsableElement(e))throw new Exception("현재 사용할 수 없는 요소입니다.");
            var p=e.Current.BoundingRectangle;Rect r;if(!GetWindowRect(h,out r))throw new Exception("크롬 창 위치를 읽지 못했습니다.");
            Click(h,(int)(p.Left+p.Width/2)-r.Left,(int)(p.Top+p.Height/2)-r.Top);
        }
        public static AutomationElement[] VisibleButtons(IntPtr h,string name) {
            var found=AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),new PropertyCondition(AutomationElement.NameProperty,name)));
            var list=new List<AutomationElement>();
            for(int i=0;i<found.Count;i++){if(IsUsableElement(found[i]))list.Add(found[i]);}
            return list.ToArray();
        }
        public static AutomationElement[] VisibleActionElements(IntPtr h,params string[] exactNames) {
            var root=AutomationElement.FromHandle(h);
            var types=new[]{ControlType.Button,ControlType.Hyperlink,ControlType.Text};
            var list=new List<AutomationElement>();
            var seenRects=new HashSet<string>();
            for(int t=0;t<types.Length;t++){
                if(t>0&&list.Count>0)break; // Prefer real Button controls first.
                var found=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,types[t]));
                for(int i=0;i<found.Count;i++){
                    var el=found[i];
                    if(!IsUsableElement(el))continue;
                    string n=(el.Current.Name??"").Trim().TrimStart('✓','✔','√',' ').Trim();
                    bool match=false;
                    for(int k=0;k<exactNames.Length;k++){if(n.Equals(exactNames[k],StringComparison.Ordinal)){match=true;break;}}
                    if(!match)continue;
                    string key=Math.Round(el.Current.BoundingRectangle.Left)+","+Math.Round(el.Current.BoundingRectangle.Top)+","+Math.Round(el.Current.BoundingRectangle.Width)+","+Math.Round(el.Current.BoundingRectangle.Height);
                    if(seenRects.Add(key))list.Add(el);
                }
            }
            return list.ToArray();
        }
        static AutomationElement[] VisibleNamedElements(IntPtr h,string name,bool excludeButtons) {
            var found=AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,name));
            var list=new List<AutomationElement>();
            for(int i=0;i<found.Count;i++){
                if(!IsUsableElement(found[i]))continue;
                var c=found[i].Current;
                if(c.BoundingRectangle.Width<=4||c.BoundingRectangle.Height<=4)continue;
                if(excludeButtons&&c.ControlType==ControlType.Button)continue;
                list.Add(found[i]);
            }
            return list.ToArray();
        }
        public static bool ClickUniqueElementByText(IntPtr h,string text) {
            var found=VisibleNamedElements(h,text,true);
            if(!AutoRules.IsUniqueCandidate(found.Length))return false;
            ClickElement(h,found[0]);
            return true;
        }
        public static bool FocusEditorTitle(IntPtr h) {
            return ClickUniqueElementByText(h,"제목");
        }
        public static bool FocusEditorBody(IntPtr h) {
            return ClickUniqueElementByText(h,"글감과 함께 나의 일상을 기록해보세요!");
        }
        public static void Activate(IntPtr h,AutomationElement e) {
            if(GetForegroundWindow()!=h)throw new Exception("다른 창이 선택돼 동작을 멈췄습니다.");
            if(!IsUsableElement(e))throw new Exception("현재 사용할 수 없는 버튼입니다.");
            object invoke;if(e.TryGetCurrentPattern(InvokePattern.Pattern,out invoke)){((InvokePattern)invoke).Invoke();return;}
            ClickElement(h,e);
        }
        public static bool ClickUniqueButton(IntPtr h,params string[] names){
            foreach(string name in names){
                var b=VisibleActionElements(h,name);
                if(AutoRules.IsUniqueCandidate(b.Length)){ClickElement(h,b[0]);return true;}
            }
            return false;
        }
        public static bool ClickMapAddButton(IntPtr h,double preferredRowTop,out string diagnostic) {
            var buttons=VisibleActionElements(h,"추가");
            if(buttons.Length==0){
                diagnostic="표시된 '추가' 버튼을 찾지 못했습니다.";
                return false;
            }
            AutomationElement chosen=null;
            if(buttons.Length==1){
                chosen=buttons[0];
            }else if(preferredRowTop>=0){
                // Pick the '추가' button vertically closest to the selected 모두컴 row.
                chosen=buttons.OrderBy(e=>Math.Abs((e.Current.BoundingRectangle.Top+e.Current.BoundingRectangle.Height/2.0)-preferredRowTop)).First();
            }else{
                diagnostic="여러 개의 '추가' 버튼 발견("+buttons.Length+"개): "+String.Join(", ",buttons.Select(e=>Math.Round(e.Current.BoundingRectangle.Top).ToString()).ToArray());
                return false;
            }
            var r=chosen.Current.BoundingRectangle;
            diagnostic="'추가' 버튼 클릭 ("+Math.Round(r.Left)+","+Math.Round(r.Top)+", 후보 "+buttons.Length+"개)";
            ClickElement(h,chosen);
            return true;
        }
        public static bool ClickMapConfirmButton(IntPtr h,out string diagnostic) {
            var buttons=VisibleActionElements(h,"확인");
            if(buttons.Length==0){
                diagnostic="표시된 '확인' 버튼을 찾지 못했습니다.";
                return false;
            }
            // In Naver SmartEditor ONE map modal, the dialog footer '확인' button is the bottom-most visible one.
            var chosen=buttons.Length==1?buttons[0]:buttons.OrderByDescending(e=>e.Current.BoundingRectangle.Top).First();
            var r=chosen.Current.BoundingRectangle;
            diagnostic="'확인' 버튼 클릭 ("+Math.Round(r.Left)+","+Math.Round(r.Top)+", 후보 "+buttons.Length+"개)";
            ClickElement(h,chosen);
            return true;
        }
        public static bool IsPublishSettingsVisible(IntPtr h) {
            return HasText(h,"공개 설정")||HasText(h,"공개설정")||HasText(h,"전체공개")||HasText(h,"전체 공개")||HasText(h,"발행 시간")||HasText(h,"발행 설정")||HasText(h,"카테고리");
        }
        public static AutomationElement PublishButton(IntPtr h,bool final,out string diagnostic) {
            var b=VisibleActionElements(h,"발행","발행하기","발행 확인")
                .GroupBy(e=>Math.Round(e.Current.BoundingRectangle.Left)+","+Math.Round(e.Current.BoundingRectangle.Top)).Select(g=>g.First()).ToArray();
            bool settings=IsPublishSettingsVisible(h);
            int index=PublishLayout.Choose(b.Select(e=>e.Current.BoundingRectangle.Top).ToArray(),final,settings);
            diagnostic="후보 "+b.Length+"개 (설정창="+settings+"): "+String.Join(", ",b.Select(e=>"'"+(e.Current.Name??"").Trim()+"'@y="+Math.Round(e.Current.BoundingRectangle.Top)).ToArray());
            if(index>=0)return b[index];
            if(final&&settings){
                // Fallback: some dialogs label the final confirm button "확인" when settings panel is open.
                var confirms=VisibleActionElements(h,"확인");
                if(confirms.Length==1){
                    diagnostic+=" → 설정창 단독 '확인' 선택";
                    return confirms[0];
                }
            }
            return null;
        }
        public static AutomationElement PublishButton(IntPtr h,bool final) {
            string ignored;
            return PublishButton(h,final,out ignored);
        }
        public static void ClickPublishButton(IntPtr h,AutomationElement button){
            if(!IsUsableElement(button))throw new Exception("발행 버튼을 확인하지 못했습니다.");
            // Chrome's InvokePattern may return without dispatching the site's mouse handler.
            ClickElement(h,button);
        }
        public static bool TryFocusWindow(IntPtr h){
            if(GetForegroundWindow()!=h)SetForegroundWindow(h);
            if(GetForegroundWindow()!=h){
                uint ignored;uint foregroundThread=GetWindowThreadProcessId(GetForegroundWindow(),out ignored),currentThread=GetCurrentThreadId();
                bool attached=foregroundThread!=0&&foregroundThread!=currentThread&&AttachThreadInput(currentThread,foregroundThread,true);
                try{BringWindowToTop(h);SetForegroundWindow(h);}finally{if(attached)AttachThreadInput(currentThread,foregroundThread,false);}
            }
            return GetForegroundWindow()==h;
        }
        public static bool MouseButtonHeld(){return (GetAsyncKeyState(1)&0x8000)!=0||(GetAsyncKeyState(2)&0x8000)!=0||(GetAsyncKeyState(4)&0x8000)!=0;}
        public static bool SameProcessWindow(IntPtr left,IntPtr right){
            if(left==IntPtr.Zero||right==IntPtr.Zero)return false;
            uint a,b;GetWindowThreadProcessId(left,out a);GetWindowThreadProcessId(right,out b);return a!=0&&a==b;
        }
        public static bool FocusPlaceSearch(IntPtr h) {
            var edits=AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit));var list=new List<AutomationElement>();
            for(int i=0;i<edits.Count;i++){var c=edits[i].Current;string n=c.Name??"";if(c.IsOffscreen||!c.IsEnabled||c.AutomationId=="view_1012"||n.Contains("글감"))continue;if(n.Contains("장소")||n.Contains("검색어")||(n.Contains("주소")&&!n.Contains("주소창")))list.Add(edits[i]);}
            if(!AutoRules.IsUniqueCandidate(list.Count))return false;list[0].SetFocus();return true;
        }
        sealed class PlaceCandidate {
            public AutomationElement Element;
            public string Text;
            public double Left;
            public double Top;
            public double CenterY;
            public bool MatchesAddress;
        }
        public static bool SelectModucomPlace(IntPtr h,out double selectedRowTop,out string diagnostic) {
            return SelectModucomPlace(h,"모두컴카페",2,out selectedRowTop,out diagnostic);
        }
        public static bool SelectModucomPlace(IntPtr h,string preferredName,int preferredOrder,out double selectedRowTop,out string diagnostic) {
            selectedRowTop=-1;
            var root=AutomationElement.FromHandle(h);
            var texts=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text));
            var byRuntime=new Dictionary<string,PlaceCandidate>();
            for(int i=0;i<texts.Count;i++){
                var el=texts[i];
                if(!IsUsableElement(el))continue;
                string name=(el.Current.Name??"").Trim();
                if(name.Length==0)continue;
                bool hasPref=!String.IsNullOrWhiteSpace(preferredName)&&AutoRules.NormalizeForCompare(name).Contains(AutoRules.NormalizeForCompare(preferredName));
                bool hasAddr=BlogRules.IsStoreAddress(name);
                if(!hasPref&&!hasAddr)continue;
                // Climb to parent ListItem/Button/Hyperlink row when available
                var row=el;
                var p=el;
                for(int d=0;d<5&&p!=null;d++,p=TreeWalker.ControlViewWalker.GetParent(p)){
                    try{
                        var t=p.Current.ControlType;
                        if(t==ControlType.ListItem||t==ControlType.Button||t==ControlType.Hyperlink){row=p;break;}
                    }catch{break;}
                }
                string key=String.Join(",",row.GetRuntimeId());
                if(byRuntime.ContainsKey(key)){
                    PlaceCandidate existing=byRuntime[key];
                    if(!existing.Text.Contains(name))existing.Text=existing.Text+" | "+name;
                    if(hasAddr)existing.MatchesAddress=true;
                }else{
                    var br=row.Current.BoundingRectangle;
                    byRuntime[key]=new PlaceCandidate{
                        Element=row,
                        Text=name,
                        Left=br.Left,
                        Top=br.Top,
                        CenterY=br.Top+br.Height/2.0,
                        MatchesAddress=hasAddr
                    };
                }
            }
            var ordered=byRuntime.Values.OrderBy(c=>c.Top).ThenBy(c=>c.Left).ToList();
            if(ordered.Count==0){
                diagnostic="모두컴/주소 일치 검색 결과 없음";
                return false;
            }
            int idx=PlaceRules.ChooseIndex(ordered.Select(c=>c.Text).ToArray(),ordered.Select(c=>c.MatchesAddress).ToArray(),preferredName,preferredOrder);
            diagnostic="후보 "+ordered.Count+"개: "+String.Join(" / ",ordered.Select((c,i)=>"#"+(i+1)+"["+c.Text.Substring(0,Math.Min(c.Text.Length,24))+"]").ToArray());
            if(idx<0)return false;
            var pick=ordered[idx];
            selectedRowTop=pick.CenterY;
            diagnostic+=" → #"+(idx+1)+" 선택";
            ClickElement(h,pick.Element);
            return true;
        }
        public static bool SelectUniquePlace(IntPtr h) {
            double ignoredTop;
            string ignoredDiag;
            return SelectModucomPlace(h,out ignoredTop,out ignoredDiag);
        }
        public static bool Uploading(IntPtr h) { return HasPrefix(h,"전송중") || HasPrefix(h,"업로드 준비 중") || HasPrefix(h,"사진을 업로드"); }
        public static void OpenNewTab(IntPtr h) {
            Focus(h);
            Ctrl(0x54); // Ctrl+T
            Thread.Sleep(250);
        }
        public static void Focus(IntPtr h) {
            if(GetForegroundWindow()!=h) { SetForegroundWindow(h);Thread.Sleep(160); }
            if(GetForegroundWindow()!=h)throw new Exception("크롬 창을 앞으로 가져오지 못했습니다. 크롬을 선택하고 다시 시도해 주세요.");
        }
        static void Send(params Input[] inputs) {
            if(SendInput((uint)inputs.Length,inputs,Marshal.SizeOf(typeof(Input)))!=inputs.Length)throw new Exception("키보드/마우스 입력이 차단됐습니다.");
        }
        static Input Key(ushort vk,bool up) { return new Input{type=1,data=new Union{keyboard=new KeyboardInput{vk=vk,flags=up?2u:0u}}}; }
        public static void Press(ushort vk) { Send(Key(vk,false),Key(vk,true)); }
        public static void Ctrl(ushort vk) { Send(Key(0x11,false),Key(vk,false),Key(vk,true),Key(0x11,true)); }
        public static void Click(IntPtr h,int x,int y) {
            if(GetForegroundWindow()!=h)throw new Exception("사용자가 다른 창을 선택해 입력을 멈췄습니다.");
            Rect r;if(!GetWindowRect(h,out r))throw new Exception("크롬 창 위치를 읽지 못했습니다.");
            if(x<0||y<0||x>=r.Width||y>=r.Height)throw new Exception("대상 위치가 크롬 창 밖입니다.");
            SetCursorPos(r.Left+x,r.Top+y);
            Send(new Input{type=0,data=new Union{mouse=new MouseInput{dwFlags=2}}},new Input{type=0,data=new Union{mouse=new MouseInput{dwFlags=4}}});
        }
        public static void ScrollTop(IntPtr h) {
            if(GetForegroundWindow()!=h)throw new Exception("다른 창이 선택돼 스크롤을 멈췄습니다.");
            Rect r;GetWindowRect(h,out r);
            SetCursorPos(r.Left+r.Width/2,r.Top+r.Height/2);
            Send(new Input{type=0,data=new Union{mouse=new MouseInput{dwFlags=0x0800,mouseData=120u*80u}}});
        }
        static void SetFormat(uint format,byte[] bytes) {
            IntPtr mem=GlobalAlloc(0x42,(UIntPtr)bytes.Length);
            if(mem==IntPtr.Zero)throw new Exception("클립보드 메모리 부족");
            IntPtr locked=GlobalLock(mem);
            if(locked==IntPtr.Zero){GlobalFree(mem);throw new Exception("클립보드 메모리 잠금 실패");}
            Marshal.Copy(bytes,0,locked,bytes.Length);GlobalUnlock(mem);
            if(SetClipboardData(format,mem)==IntPtr.Zero){GlobalFree(mem);throw new Exception("클립보드 저장 실패");}
        }
        static void Clipboard(IntPtr owner,Action write) {
            bool opened=false;
            for(int i=0;i<10;i++){if(OpenClipboard(owner)){opened=true;break;}Thread.Sleep(50);}
            if(!opened)throw new Exception("다른 프로그램이 클립보드를 사용하고 있습니다.");
            try{if(!EmptyClipboard())throw new Exception("클립보드를 비울 수 없습니다.");write();}finally{CloseClipboard();}
        }
        public static void CopyText(IntPtr owner,string text) { Clipboard(owner,delegate {SetFormat(13,Encoding.Unicode.GetBytes(text+"\0"));}); }
        public static void CopyBody(IntPtr owner,Post post) {
            Clipboard(owner,delegate{SetFormat(13,Encoding.Unicode.GetBytes(post.PlainText+"\0"));SetFormat(RegisterClipboardFormat("HTML Format"),Post.HtmlClipboard(post.BodyHtml));});
        }
        public static void CopyImage(IntPtr owner,Bitmap bitmap) {
            using(var bmp=new MemoryStream())using(var png=new MemoryStream()){
                bitmap.Save(bmp,ImageFormat.Bmp);bitmap.Save(png,ImageFormat.Png);
                byte[] full=bmp.ToArray(),dib=new byte[full.Length-14];Buffer.BlockCopy(full,14,dib,0,dib.Length);
                Clipboard(owner,delegate{SetFormat(8,dib);SetFormat(RegisterClipboardFormat("PNG"),png.ToArray());});
            }
        }
    }
}