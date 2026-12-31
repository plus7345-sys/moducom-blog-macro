using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace ModuBlog {
    sealed class ImageCaptureForm : Form {
        readonly PictureBox picture=new PictureBox();
        readonly Timer clock=new Timer();
        public ImageCaptureForm(Bitmap source,Action<Bitmap> done,Action<string> failed){
            Text="첫 번째 그림 캡처 중";FormBorderStyle=FormBorderStyle.FixedToolWindow;StartPosition=FormStartPosition.CenterScreen;TopMost=true;ShowInTaskbar=false;
            var work=Screen.PrimaryScreen.WorkingArea;double scale=Math.Min(1.0,Math.Min((work.Width-100.0)/source.Width,(work.Height-160.0)/source.Height));
            ClientSize=new Size(Math.Max(1,(int)(source.Width*scale)),Math.Max(1,(int)(source.Height*scale)));
            picture.Dock=DockStyle.Fill;picture.Image=source;picture.SizeMode=PictureBoxSizeMode.StretchImage;Controls.Add(picture);
            clock.Interval=450;clock.Tick+=delegate{
                clock.Stop();Bitmap capture=null;
                try{Refresh();var point=picture.PointToScreen(Point.Empty);capture=new Bitmap(picture.Width,picture.Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                    using(var g=Graphics.FromImage(capture))g.CopyFromScreen(point,Point.Empty,picture.ClientSize,CopyPixelOperation.SourceCopy);
                    Hide();var result=capture;capture=null;done(result);
                }catch(Exception ex){if(capture!=null)capture.Dispose();failed(ex.Message);}finally{Close();}
            };
            Shown+=delegate{clock.Start();};FormClosed+=delegate{clock.Dispose();};
        }
    }
    public sealed class MacroFormV2 : Form {
        string activeBlog="";
        string source;
        readonly string sourceConfigPath;
        readonly string settingsPath;
        readonly MacroSettings settings;
        readonly History history;
        readonly ComboBox chrome=new ComboBox(),files=new ComboBox();
        readonly TextBox sourceBox=new TextBox();
        readonly Label filesCount=new Label();
        readonly TextBox mapAddrBox=new TextBox(),placeNameBox=new TextBox();
        readonly NumericUpDown placeOrderBox=new NumericUpDown();
        readonly NumericUpDown batchCountBox=new NumericUpDown();
        readonly NumericUpDown batchDelayBox=new NumericUpDown();
        readonly Label status=new Label();
        readonly TextBox log=new TextBox();
        readonly Timer timer=new Timer();
        readonly Timer returnTimer=new Timer();
        readonly Timer focusWatch=new Timer();
        readonly RadioButton alwaysActive=new RadioButton();
        readonly RadioButton alwaysInactive=new RadioButton();
        readonly CheckBox autoPublish=new CheckBox();
        readonly Button map=new Button();
        readonly Button autoRun=new Button();
        Post current;Bitmap image;ImageCaptureForm capture;IntPtr target;
        int job,baselineImages;DateTime due,deadline;
        double selectedPlaceRowTop=-1;
        bool ticking,mapOpen,inAction,autoMode,batchActive,mapEnterRetried;
        DateTime mapSearchAt=DateTime.MinValue,bodyPasteAt=DateTime.MinValue;
        int batchTarget=1,batchDone=0;
        DateTime outsideSince=DateTime.MinValue;
        public MacroFormV2(string directory){
            sourceConfigPath=Path.Combine(directory,"원고폴더.txt");
            source=LoadSourceFolder(directory);
            settingsPath=Path.Combine(directory,"매크로설정.xml");
            settings=MacroSettings.Load(settingsPath);
            history=new History(Path.Combine(directory,"발행기록.xml"));
            Text="모두컴 블로그 매크로 v2.7 · 항상 활성화";ClientSize=new Size(740,712);MinimumSize=new Size(756,751);Font=new Font("맑은 고딕",10);StartPosition=FormStartPosition.CenterScreen;
            Add(new Label{Text="원고 선택 → 준비 → 블로그에서 넣을 위치 클릭 → 아래 버튼",Left=20,Top=16,Width=700,Height=26});
            chrome.SetBounds(20,53,570,30);chrome.DropDownStyle=ComboBoxStyle.DropDownList;Add(chrome);Button("창 새로고침",600,51,120,delegate{RefreshWindows();});
            Add(new Label{Text="원고 폴더:",Left=20,Top=95,Width=80,Height=24});
            sourceBox.SetBounds(100,92,490,28);sourceBox.ReadOnly=true;sourceBox.BackColor=SystemColors.Window;sourceBox.Text=source;Add(sourceBox);
            var pickFolder=new Button{Text="폴더 선택",Left=600,Top=90,Width=120,Height=32};pickFolder.Click+=delegate{Run(delegate{ChooseSourceFolder();});};Add(pickFolder);
            files.SetBounds(20,137,570,30);files.DropDownStyle=ComboBoxStyle.DropDownList;Add(files);
            filesCount.SetBounds(598,141,122,26);filesCount.TextAlign=ContentAlignment.MiddleRight;filesCount.ForeColor=Color.FromArgb(0,90,160);filesCount.Font=new Font(Font,FontStyle.Bold);filesCount.Text="남은 원고: 0개";Add(filesCount);
            files.SelectedIndexChanged+=delegate{if(job==0){map.Text="지도 넣기";LoadSelected();}};
            Button("준비 · 빈 글쓰기",20,185,200,delegate{Prepare();});Button("멈춤 (F9)",230,185,140,delegate{Stop("멈췄습니다. 원본과 작성 내용은 그대로입니다.");});
            autoRun.Text="전체 자동 실행";autoRun.SetBounds(382,185,165,36);autoRun.Font=new Font(Font,FontStyle.Bold);autoRun.Click+=delegate{Run(delegate{StartFullAuto();});};Add(autoRun);
            autoPublish.Text="자동 발행 포함";autoPublish.SetBounds(560,189,160,28);autoPublish.Checked=false;Add(autoPublish);
            Add(new Label{Text="연속 올리기:",Left=20,Top=236,Width=92,Height=24});
            batchCountBox.SetBounds(114,232,64,28);batchCountBox.Minimum=1;batchCountBox.Maximum=500;batchCountBox.Value=1;Add(batchCountBox);
            Add(new Label{Text="(최대 500)",Left=182,Top=236,Width=82,Height=24,ForeColor=Color.FromArgb(80,80,80)});
            Add(new Label{Text="글 사이 대기(초):",Left=270,Top=236,Width=118,Height=24});
            batchDelayBox.SetBounds(390,232,62,28);batchDelayBox.Minimum=10;batchDelayBox.Maximum=600;batchDelayBox.Value=settings.BatchDelaySec;Add(batchDelayBox);
            batchDelayBox.ValueChanged+=delegate{SaveMapSettings();};
            Add(new Label{Text="· 완료 글 자동 저장·건너뜀",Left=462,Top=236,Width=260,Height=24,ForeColor=Color.FromArgb(60,60,60)});
            Add(new Label{Text="제목·내용·그림은 블로그의 마지막 커서 위치에 붙여넣습니다. F6/F7 위치 등록은 없습니다.",Left=20,Top=264,Width=700,Height=22});
            Button("제목 넣기",20,288,150,delegate{Paste(1);});Button("첫 그림 캡처 넣기",180,288,200,delegate{CaptureFirstImage();});Button("내용 넣기",390,288,150,delegate{Paste(2);});
            map.Text="지도 넣기";map.SetBounds(550,288,170,36);map.Click+=delegate{Run(delegate{Map();});};Add(map);
            Button("지도 확인",20,341,120,delegate{ConfirmMap();});
            Button("발행 창 열기",150,341,130,delegate{OpenPublishPanel();});
            Button("최종 발행 (✓ 발행)",290,341,165,delegate{ConfirmFinalPublish();});
            Add(new Label{Text="순서: 지도확인 → 발행창 → 최종발행",Left=466,Top=348,Width=254,Height=30,ForeColor=Color.FromArgb(60,60,60)});
            alwaysActive.Text="항상 활성화 (항상 위에 고정 · 자동 복귀)";alwaysActive.SetBounds(20,392,330,30);alwaysActive.Checked=true;Add(alwaysActive);
            alwaysInactive.Text="항상 비활성화 (일반 창 · 다른 작업 가능)";alwaysInactive.SetBounds(365,392,355,30);alwaysInactive.Checked=false;Add(alwaysInactive);
            alwaysActive.CheckedChanged+=delegate{ApplyWindowMode();};
            alwaysInactive.CheckedChanged+=delegate{ApplyWindowMode();};
            Add(new Label{Text="지도 주소:",Left=20,Top=435,Width=80,Height=24});
            mapAddrBox.SetBounds(100,431,246,28);mapAddrBox.Text=settings.MapAddress;Add(mapAddrBox);
            Add(new Label{Text="선택 상호명:",Left=354,Top=435,Width=94,Height=24});
            placeNameBox.SetBounds(450,431,142,28);placeNameBox.Text=settings.PlaceName;Add(placeNameBox);
            Add(new Label{Text="순번:",Left=600,Top=435,Width=44,Height=24});
            placeOrderBox.SetBounds(646,431,74,28);placeOrderBox.Minimum=1;placeOrderBox.Maximum=20;placeOrderBox.Value=settings.PlaceOrder;Add(placeOrderBox);
            mapAddrBox.Leave+=delegate{SaveMapSettings();};
            placeNameBox.Leave+=delegate{SaveMapSettings();};
            placeOrderBox.ValueChanged+=delegate{SaveMapSettings();};
            TopMost=true;
            status.SetBounds(20,482,700,56);status.ForeColor=Color.FromArgb(0,90,160);status.Font=new Font(Font,FontStyle.Bold);Add(status);
            log.SetBounds(20,546,700,148);log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;Add(log);
            RefreshWindows();RefreshFiles();timer.Interval=350;timer.Tick+=delegate{Tick();};timer.Start();
            returnTimer.Tick+=delegate{
                if(Desktop.MouseButtonHeld())return;
                returnTimer.Stop();if(IsDisposed||!Visible||WindowState==FormWindowState.Minimized||!alwaysActive.Checked||inAction||job!=0||autoMode)return;
                ActivateMacro();
            };
            focusWatch.Interval=80;focusWatch.Tick+=delegate{
                if(IsDisposed||!Visible||WindowState==FormWindowState.Minimized||!alwaysActive.Checked||inAction||job!=0||autoMode||returnTimer.Enabled){outsideSince=DateTime.MinValue;return;}
                var foreground=Desktop.GetForegroundWindow();
                if(foreground==IntPtr.Zero||Desktop.SameProcessWindow(foreground,Handle)||Desktop.MouseButtonHeld()){outsideSince=DateTime.MinValue;return;}
                if(outsideSince==DateTime.MinValue){outsideSince=DateTime.Now;return;}
                if((DateTime.Now-outsideSince).TotalMilliseconds<350)return;
                ActivateMacro();outsideSince=DateTime.Now;
            };focusWatch.Start();
            Shown+=delegate{if(!Desktop.RegisterHotKey(Handle,9,0x4000,0x78))Note("F9를 다른 앱이 사용합니다. 화면의 멈춤 버튼을 사용하세요.");};
            FormClosing+=delegate{timer.Stop();focusWatch.Stop();focusWatch.Dispose();returnTimer.Stop();returnTimer.Dispose();Desktop.UnregisterHotKey(Handle,9);if(capture!=null&&!capture.IsDisposed)capture.Close();if(image!=null)image.Dispose();};
        }
        string LoadSourceFolder(string directory){
            try{
                if(File.Exists(sourceConfigPath)){
                    string saved=File.ReadAllText(sourceConfigPath,Encoding.UTF8).Trim();
                    if(!String.IsNullOrWhiteSpace(saved)&&Directory.Exists(saved))return saved;
                }
            }catch{}
            var parent=Directory.GetParent(directory);
            return Path.Combine(parent!=null?parent.FullName:directory,"모두컴_SNS게시물");
        }
        void ChooseSourceFolder(){
            Idle();
            using(var dlg=new FolderBrowserDialog()){
                dlg.Description="올릴 HTML 원고 파일이 들어 있는 폴더를 선택하세요.";
                dlg.ShowNewFolderButton=false;
                if(!String.IsNullOrWhiteSpace(source)&&Directory.Exists(source))dlg.SelectedPath=source;
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                source=dlg.SelectedPath;
                sourceBox.Text=source;
                try{File.WriteAllText(sourceConfigPath,source,Encoding.UTF8);}catch{}
                current=null;if(image!=null){image.Dispose();image=null;}
                RefreshFiles();
            }
        }
        void Add(Control c){Controls.Add(c);}
        void Button(string text,int x,int y,int width,Action action){var b=new Button{Text=text,Left=x,Top=y,Width=width,Height=36};b.Click+=delegate{Run(action);};Add(b);}
        void Run(Action action){returnTimer.Stop();outsideSince=DateTime.MinValue;inAction=true;try{action();}catch(Exception ex){Stop(ex.Message);}finally{inAction=false;if(job==0&&!autoMode&&!returnTimer.Enabled)ReturnToMacro(350);}}
        void ReturnToMacro(int delay){returnTimer.Stop();if(!alwaysActive.Checked)return;returnTimer.Interval=delay;returnTimer.Start();}
        void ApplyWindowMode(){
            outsideSince=DateTime.MinValue;
            bool pin=alwaysActive.Checked;
            TopMost=pin;
            Text=pin?"모두컴 블로그 매크로 v2.7 · 항상 활성화":"모두컴 블로그 매크로 v2.7 · 일반 창 (비활성화)";
            if(!pin)returnTimer.Stop();
        }
        void ActivateMacro(){
            if(!alwaysActive.Checked)return;
            outsideSince=DateTime.MinValue;
            // Keep the form pinned above Chrome without clicking inside the browser editor.
            TopMost=true;
            BringToFront();
            Activate();
            Desktop.TryFocusWindow(Handle);
        }
        void Note(string s){status.Text=s;log.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+s+Environment.NewLine);}
        void Stop(string s){job=0;autoMode=false;batchActive=false;batchDone=0;selectedPlaceRowTop=-1;mapEnterRetried=false;files.Enabled=true;autoRun.Enabled=true;map.Text="지도 넣기";if(capture!=null&&!capture.IsDisposed)capture.Close();Note(s);ReturnToMacro(250);}
        void AutoPause(string s){job=0;autoMode=false;batchActive=false;batchDone=0;mapEnterRetried=false;files.Enabled=true;autoRun.Enabled=true;if(capture!=null&&!capture.IsDisposed)capture.Close();Note(s);ReturnToMacro(350);}
        void AutoFinish(string s){job=0;autoMode=false;batchActive=false;batchDone=0;selectedPlaceRowTop=-1;mapEnterRetried=false;files.Enabled=true;autoRun.Enabled=true;if(capture!=null&&!capture.IsDisposed)capture.Close();Note(s);ReturnToMacro(350);}
        void Idle(){if(job!=0||autoMode)throw new Exception("현재 동작이 끝날 때까지 기다리거나 멈춤(F9)을 누르세요.");}
        void Ready(){if(current==null)throw new Exception("올릴 원고를 먼저 선택하세요.");}
        void Pick(){var w=chrome.SelectedItem as ChromeTarget;if(w==null||!Desktop.IsWindow(w.Handle))throw new Exception("로그인한 크롬 창을 선택하세요. (창 새로고침 확인)");target=w.Handle;}
        string DetectActiveBlog(string address,bool required){
            string detected=BlogRules.ExtractBlogId(address,"");
            if(!String.IsNullOrEmpty(detected))activeBlog=detected;
            if(required&&String.IsNullOrEmpty(activeBlog))
                throw new Exception("현재 크롬 탭에서 네이버 블로그 계정을 확인하지 못했습니다. 로그인 후 본인 블로그(blog.naver.com/내아이디) 화면을 열어 둔 상태에서 다시 실행하세요.");
            return activeBlog;
        }
        void Editor(){Pick();Desktop.Focus(target);string addr=Desktop.Address(target);DetectActiveBlog(addr,true);if(!BlogRules.IsEditor(addr,activeBlog))throw new Exception("현재 열린 블로그("+activeBlog+")의 글쓰기 화면에서 사용할 수 있습니다.");}
        void Lock(int state,int delay,int timeout){returnTimer.Stop();outsideSince=DateTime.MinValue;job=state;due=DateTime.Now.AddMilliseconds(delay);deadline=DateTime.Now.AddSeconds(timeout);files.Enabled=false;autoRun.Enabled=false;}
        void Unlock(){job=0;autoMode=false;mapEnterRetried=false;files.Enabled=true;autoRun.Enabled=true;ReturnToMacro(350);}
        void RefreshWindows(){Idle();chrome.Items.Clear();foreach(var w in Desktop.Windows())chrome.Items.Add(w);if(chrome.Items.Count>0)chrome.SelectedIndex=0;}
        string CurrentMapAddress(){return String.IsNullOrWhiteSpace(mapAddrBox.Text)?"인천 부평구 경원대로1367번길 15":mapAddrBox.Text.Trim();}
        string CurrentPlaceName(){return (placeNameBox.Text??"").Trim();}
        int CurrentPlaceOrder(){return (int)placeOrderBox.Value;}
        int CurrentBatchTarget(){return (int)batchCountBox.Value;}
        int CurrentBatchDelaySec(){return (int)batchDelayBox.Value;}
        void SaveMapSettings(){
            settings.MapAddress=CurrentMapAddress();
            settings.PlaceName=CurrentPlaceName();
            settings.PlaceOrder=CurrentPlaceOrder();
            settings.BatchDelaySec=CurrentBatchDelaySec();
            settings.Save(settingsPath);
        }
        void SubmitMapSearch(){
            Desktop.CopyText(Handle,CurrentMapAddress());
            Desktop.Ctrl(0x41);
            System.Threading.Thread.Sleep(120);
            Desktop.Ctrl(0x56);
            System.Threading.Thread.Sleep(400);
            Desktop.Press(0x0D);
            mapEnterRetried=false;
            mapSearchAt=DateTime.Now;
        }
        bool TryRetryMapEnter(){
            if(mapEnterRetried||mapSearchAt==DateTime.MinValue)return false;
            if((DateTime.Now-mapSearchAt).TotalMilliseconds<2200)return false;
            mapEnterRetried=true;
            if(Desktop.FocusPlaceSearch(target)){
                System.Threading.Thread.Sleep(150);
                Desktop.Press(0x0D);
                Note("지도 검색 목록이 아직 보이지 않아 엔터(Enter)를 다시 입력합니다.");
                return true;
            }
            return false;
        }
        bool IsBodyReflected(){
            string plain=current==null?"":(current.PlainText??"");
            if(plain.Length==0)return true;
            if(Desktop.HasNormalizedText(target,plain,12))return true;
            if(plain.Length>60){
                string mid=plain.Substring(Math.Min(plain.Length-20,plain.Length/3));
                if(Desktop.HasNormalizedText(target,mid,10))return true;
            }
            if(plain.Length>30){
                string tail=plain.Substring(Math.Max(0,plain.Length-30));
                if(Desktop.HasNormalizedText(target,tail,10))return true;
            }
            // Fallback: Chrome UIA sometimes omits pasted RichText spans inside SmartEditor ONE.
            if(bodyPasteAt!=DateTime.MinValue&&(DateTime.Now-bodyPasteAt).TotalMilliseconds>=5000&&!Desktop.HasText(target,"글감과 함께 나의 일상을 기록해보세요!")){
                Note("전체 자동 · 본문 붙여넣기 대기 완료 → 지도 넣기 단계로 진행");
                return true;
            }
            return false;
        }
        void RefreshFilesListOnly(){
            files.Items.Clear();
            if(!Directory.Exists(source))return;
            foreach(string f in Directory.GetFiles(source,"*.html").OrderBy(Post.FileNumber).ThenBy(Path.GetFileName))
                if(!history.HasName(Path.GetFileName(f)))files.Items.Add(Path.GetFileName(f));
            filesCount.Text="남은 원고: "+files.Items.Count+"개";
        }
        void RefreshFiles(){
            files.Items.Clear();
            if(String.IsNullOrWhiteSpace(source)||!Directory.Exists(source)){
                filesCount.Text="남은 원고: 0개";
                Note("원고 폴더가 없습니다. 상단 ‘폴더 선택’ 버튼으로 HTML 폴더를 선택하세요.");
                return;
            }
            foreach(string f in Directory.GetFiles(source,"*.html").OrderBy(Post.FileNumber).ThenBy(Path.GetFileName))if(!history.HasName(Path.GetFileName(f)))files.Items.Add(Path.GetFileName(f));
            filesCount.Text="남은 원고: "+files.Items.Count+"개";
            files.SelectedIndex=-1;Note("남은 원고 "+files.Items.Count+"개 · 콤보박스에서 올릴 원고 파일을 선택하세요.");
        }
        void LoadSelected(){current=null;if(image!=null){image.Dispose();image=null;}if(files.SelectedItem==null)return;try{current=Post.Load(Path.Combine(source,(string)files.SelectedItem),source);image=current.Image();Note("선택: "+current.Number+"번 · "+current.Title);}catch(Exception ex){Note(ex.Message);}}
        bool IsEmptyEditor(){return Desktop.HasText(target,"제목")&&Desktop.HasText(target,"글감과 함께 나의 일상을 기록해보세요!");}
        bool IsBrokenEditorPopup(){return Desktop.HasText(target,"삭제되었거나 존재하지 않는 게시물입니다.")||Desktop.HasText(target,"존재하지 않는 게시물입니다.");}
        void NavigateNewEditor(string currentAddress,bool openNewTabIfOtherSite){
            Uri uri;
            bool isNaverBlog=Uri.TryCreate(currentAddress.StartsWith("http")?currentAddress:"https://"+currentAddress,UriKind.Absolute,out uri)&&uri.Host.Equals("blog.naver.com",StringComparison.OrdinalIgnoreCase);
            if(!isNaverBlog&&openNewTabIfOtherSite){
                Desktop.OpenNewTab(target);
            }
            string url=BlogRules.NewPostUrl(activeBlog);
            Desktop.CopyText(Handle,url);
            Desktop.Ctrl(0x4C);
            System.Threading.Thread.Sleep(150);
            Desktop.Ctrl(0x41);
            System.Threading.Thread.Sleep(80);
            Desktop.Ctrl(0x56);
            System.Threading.Thread.Sleep(200);
            Desktop.Press(0x0D);
        }
        void Prepare(){
            Idle();Ready();Pick();Desktop.Focus(target);string address=Desktop.Address(target);DetectActiveBlog(address,true);
            if(BlogRules.IsEditor(address,activeBlog)){
                if(IsBrokenEditorPopup()){Note("삭제되었거나 존재하지 않는 게시물 팝업이 떠 있습니다. 팝업 확인을 누른 뒤 다시 시도하세요.");return;}
                bool empty=IsEmptyEditor();
                Note(empty?"빈 글쓰기 준비 완료. 원하는 입력 위치를 클릭하세요.":"이미 작성 중인 글입니다. 기존 내용을 덮어쓰지 않았습니다. 새 글이 필요하면 먼저 현재 글을 저장하세요.");return;
            }
            NavigateNewEditor(address,true);
            Lock(1,900,30);Note("빈 글쓰기 화면을 열고 있습니다: "+BlogRules.NewPostUrl(activeBlog));
        }
        void Paste(int kind){Idle();Ready();Editor();if(kind==1)Desktop.CopyText(Handle,current.Title);else Desktop.CopyBody(Handle,current);Desktop.Ctrl(0x56);Note(kind==1?"마지막 커서 위치에 제목을 넣었습니다.":"마지막 커서 위치에 내용을 넣었습니다. 중복 제목과 내장 이미지는 제외했습니다.");ReturnToMacro(600);}
        void CaptureFirstImage(){
            Idle();Ready();Editor();files.Enabled=false;autoRun.Enabled=false;job=2;Note("첫 번째 그림을 화면에 표시해 캡처합니다.");
            capture=new ImageCaptureForm(image,delegate(Bitmap bitmap){try{if(job!=2){bitmap.Dispose();return;}Desktop.CopyImage(Handle,bitmap);bitmap.Dispose();Desktop.Focus(target);if(!BlogRules.IsEditor(Desktop.Address(target),activeBlog))throw new Exception("블로그 화면이 바뀌어 붙여넣기를 중지했습니다.");Desktop.Ctrl(0x56);Unlock();Note("첫 그림 캡처를 마지막 커서 위치에 붙여넣었습니다. 업로드 완료를 확인하세요.");ReturnToMacro(800);}catch(Exception ex){Stop(ex.Message);}},delegate(string s){Stop("캡처 실패: "+s);});capture.Show();
        }
        void Map(){
            Idle();Editor();selectedPlaceRowTop=-1;mapEnterRetried=false;
            if(!Desktop.ClickUniqueButton(target,"장소 추가","장소"))throw new Exception("장소 추가 버튼을 찾지 못했습니다. 크롬 창을 최대화해 주세요.");mapOpen=true;Lock(3,600,15);Note("지도 검색창을 열고 있습니다.");
        }
        void ConfirmMap(){
            if(job==3||job==4)Unlock();else Idle();
            Editor();
            if(!mapOpen)throw new Exception("먼저 지도 넣기로 지도 검색창을 열어 주세요.");
            string diag;
            if(!Desktop.ClickMapConfirmButton(target,out diag))throw new Exception("지도 확인 실패: "+diag);
            mapOpen=false;Note("지도 확인 완료 · "+diag);
            ReturnToMacro(600);
        }
        void OpenPublishPanel(){
            Idle();Editor();
            string diag;
            var btn=Desktop.PublishButton(target,false,out diag);
            if(btn==null)throw new Exception("우측 상단 '발행' 버튼을 찾지 못했습니다 ("+diag+").");
            Desktop.ClickPublishButton(target,btn);
            Note("1차 발행 창 열기 완료 · "+diag+" — 설정 확인 후 '최종 발행 (✓ 발행)'을 누르세요.");
            ReturnToMacro(700);
        }
        void ConfirmFinalPublish(){
            Idle();Editor();
            string diag;
            var btn=Desktop.PublishButton(target,true,out diag);
            if(btn==null)throw new Exception("발행 설정창의 '✓ 발행' 버튼을 찾지 못했습니다 ("+diag+"). 먼저 '발행 창 열기'를 눌러 주세요.");
            Desktop.ClickPublishButton(target,btn);
            Lock(23,1800,18);
            Note("최종 발행/확인 클릭 ("+diag+") → 발행 결과 주소 확인 중");
        }
        void StartFullAuto(){
            int req=CurrentBatchTarget();
            batchTarget=req;batchDone=0;
            batchActive=(req>1);
            if(batchActive&&!autoPublish.Checked){
                throw new Exception("연속 올리기("+req+"개)를 쓰려면 '자동 발행 포함'을 먼저 체크해 주세요.");
            }
            Note("전체 자동 실행 시작 요청 (목표="+req+"개, 자동 발행="+(autoPublish.Checked?"켜짐":"꺼짐")+")");
            Idle();Ready();Pick();
            if(image==null)throw new Exception("첫 번째 그림을 불러오지 못했습니다. 다른 원고를 선택해 주세요.");
            Desktop.Focus(target);
            string address=Desktop.Address(target);
            DetectActiveBlog(address,true);
            Note("대상 블로그: "+activeBlog+" / 현재 탭: "+(String.IsNullOrWhiteSpace(address)?"(주소 읽기 불가)":address));
            autoMode=true;mapOpen=false;selectedPlaceRowTop=-1;mapEnterRetried=false;bodyPasteAt=DateTime.MinValue;returnTimer.Stop();outsideSince=DateTime.MinValue;
            if(BlogRules.IsEditor(address,activeBlog)){
                if(IsBrokenEditorPopup()){autoMode=false;batchActive=false;throw new Exception("삭제되었거나 존재하지 않는 게시물 팝업이 떠 있습니다. 확인을 누른 뒤 다시 실행하세요.");}
                if(!IsEmptyEditor()){autoMode=false;batchActive=false;throw new Exception("이미 작성 중인 글입니다. 기존 내용을 덮어쓰지 않고 멈췄습니다.");}
                Lock(11,300,15);Note("전체 자동 · 빈 편집기 확인, 제목 입력 준비 중 (F9로 멈춤)");
                return;
            }
            NavigateNewEditor(address,true);
            Lock(10,900,35);Note("전체 자동 · 새 탭/편집기 여는 중: "+BlogRules.NewPostUrl(activeBlog)+" (F9로 멈춤)");
        }
        void EnsureAutoEditor(){
            if(Desktop.GetForegroundWindow()!=target)Desktop.Focus(target);
            if(!BlogRules.IsEditor(Desktop.Address(target),activeBlog))throw new Exception("편집기 화면을 벗어나 전체 자동 실행을 멈췄습니다.");
        }
        void StartAutoImageCapture(){
            if(job!=13||!autoMode)return;
            EnsureAutoEditor();
            baselineImages=Desktop.ImageCount(target);
            Lock(13,0,45);
            Note("전체 자동 · 첫 번째 그림 캡처 중 (F9로 멈춤)");
            capture=new ImageCaptureForm(image,delegate(Bitmap bitmap){
                try{
                    if(job!=13||!autoMode){bitmap.Dispose();return;}
                    Desktop.CopyImage(Handle,bitmap);bitmap.Dispose();
                    Desktop.Focus(target);
                    if(!BlogRules.IsEditor(Desktop.Address(target),activeBlog))throw new Exception("블로그 화면이 바뀌어 붙여넣기를 중지했습니다.");
                    Desktop.Ctrl(0x56);
                    Lock(14,1200,45);
                    Note("전체 자동 · 첫 그림 붙여넣기 완료, 업로드 대기 중");
                }catch(Exception ex){Stop("전체 자동 · "+ex.Message);}
            },delegate(string s){Stop("전체 자동 · 캡처 실패: "+s);});
            capture.Show();
        }
        void TickAuto(){
            if(job==10){
                if(BlogRules.IsEditor(Desktop.Address(target),activeBlog)&&IsEmptyEditor()){Lock(11,450,15);Note("전체 자동 · 빈 글쓰기 준비 완료, 제목을 입력합니다.");}
                else if(DateTime.Now>deadline)throw new Exception("빈 편집기를 확인하지 못했습니다. 로그인·팝업을 직접 확인하세요.");
                else due=DateTime.Now.AddMilliseconds(600);
            }
            else if(job==11){
                EnsureAutoEditor();
                if(!Desktop.FocusEditorTitle(target)){AutoPause("전체 자동 일시정지 · 제목 입력란을 하나로 확인하지 못했습니다. 제목을 클릭하고 ‘제목 넣기’부터 진행하세요.");return;}
                Desktop.CopyText(Handle,current.Title);Desktop.Ctrl(0x56);
                Lock(12,700,12);Note("전체 자동 · 제목 입력 완료, 본문으로 이동 중");
            }
            else if(job==12){
                EnsureAutoEditor();
                string titleKey=AutoRules.FirstKey(current.Title,10);
                bool textMatched=(titleKey.Length>0&&(Desktop.HasText(target,current.Title)||Desktop.HasNormalizedText(target,current.Title,10)));
                bool placeholderGone=!Desktop.HasText(target,"제목");
                if(titleKey.Length>0&&!textMatched&&!placeholderGone){
                    if(DateTime.Now>deadline){AutoPause("전체 자동 일시정지 · 제목 반영을 확인하지 못했습니다. 제목을 확인한 뒤 이어서 진행하세요.");return;}
                    due=DateTime.Now.AddMilliseconds(500);return;
                }
                if(!textMatched&&placeholderGone){
                    Note("전체 자동 · 제목 자리표시자 변경 확인 → 본문으로 이동");
                }
                if(!Desktop.FocusEditorBody(target))Desktop.Press(0x0D);
                job=13;due=DateTime.Now.AddMilliseconds(450);deadline=DateTime.Now.AddSeconds(45);
                StartAutoImageCapture();
            }
            else if(job==14){
                EnsureAutoEditor();
                if(Desktop.ImageCount(target)>baselineImages&&!Desktop.Uploading(target)){Lock(15,500,15);Note("전체 자동 · 이미지 업로드 확인, 본문 내용을 입력합니다.");}
                else if(DateTime.Now>deadline){AutoPause("전체 자동 일시정지 · 이미지 업로드 완료를 자동 확인하지 못했습니다. 본문을 확인한 뒤 ‘내용 넣기’부터 이어서 진행하세요.");}
                else due=DateTime.Now.AddMilliseconds(800);
            }
            else if(job==15){
                EnsureAutoEditor();
                Desktop.Press(0x0D);
                Desktop.CopyBody(Handle,current);Desktop.Ctrl(0x56);
                bodyPasteAt=DateTime.Now;
                Lock(16,1200,20);Note("전체 자동 · 본문 내용 붙여넣기 완료, 반영 확인 중");
            }
            else if(job==16){
                EnsureAutoEditor();
                if(!IsBodyReflected()){
                    if(DateTime.Now>deadline){AutoPause("전체 자동 일시정지 · 본문 반영을 확인하지 못했습니다. 내용을 확인한 뒤 ‘지도 넣기’를 눌러 주세요.");return;}
                    due=DateTime.Now.AddMilliseconds(600);return;
                }
                if(!Desktop.ClickUniqueButton(target,"장소 추가","장소")){AutoPause("전체 자동 일시정지 · ‘장소 추가’ 버튼을 찾지 못했습니다. 크롬 창을 확인한 뒤 ‘지도 넣기’를 눌러 주세요.");return;}
                mapOpen=true;selectedPlaceRowTop=-1;mapEnterRetried=false;Lock(17,800,15);Note("전체 자동 · 지도 검색창 여는 중");
            }
            else if(job==17){
                EnsureAutoEditor();
                if(Desktop.FocusPlaceSearch(target)){SubmitMapSearch();Lock(18,1500,15);Note("전체 자동 · 주소 검색 중: "+CurrentMapAddress());}
                else if(DateTime.Now>deadline){AutoPause("전체 자동 일시정지 · 지도 검색창을 확인하지 못했습니다. 주소를 직접 검색·선택하고 ‘추가’ → ‘지도 확인’을 진행하세요.");}
                else due=DateTime.Now.AddMilliseconds(600);
            }
            else if(job==18){
                EnsureAutoEditor();
                string diag;
                if(Desktop.SelectModucomPlace(target,CurrentPlaceName(),CurrentPlaceOrder(),out selectedPlaceRowTop,out diag)){
                    Lock(19,700,12);
                    Note("전체 자동 · 지도 선택: "+diag);
                }else if(TryRetryMapEnter()){
                    due=DateTime.Now.AddMilliseconds(1500);
                }else if(DateTime.Now>deadline){
                    AutoPause("전체 자동 일시정지 · 지도 선택 실패: "+diag+" — 직접 선택 후 ‘추가’·‘지도 확인’을 누르세요.");
                }else due=DateTime.Now.AddMilliseconds(800);
            }
            else if(job==19){
                EnsureAutoEditor();
                string diag;
                if(Desktop.ClickMapAddButton(target,selectedPlaceRowTop,out diag)){
                    Lock(20,900,12);
                    Note("전체 자동 · "+diag);
                }else if(DateTime.Now>deadline){
                    AutoPause("전체 자동 일시정지 · 지도 추가 실패: "+diag+" — 네이버에서 ‘추가’를 직접 누른 뒤 ‘지도 확인’을 누르세요.");
                }else due=DateTime.Now.AddMilliseconds(600);
            }
            else if(job==20){
                EnsureAutoEditor();
                string diag;
                if(Desktop.ClickMapConfirmButton(target,out diag)){
                    mapOpen=false;
                    if(!autoPublish.Checked){AutoFinish("전체 자동 입력 완료 · "+diag+" — 내용을 확인하고 네이버에서 발행을 직접 눌러 주세요.");return;}
                    Lock(21,1200,15);Note("전체 자동 · "+diag+" → 1차 발행 버튼 확인 중");
                }else if(DateTime.Now>deadline){
                    AutoPause("전체 자동 일시정지 · 지도 확인 실패: "+diag);
                }else due=DateTime.Now.AddMilliseconds(700);
            }
            else if(job==21){
                EnsureAutoEditor();
                if(!autoPublish.Checked){AutoFinish("자동 발행 옵션이 꺼져 있어 발행을 멈췄습니다. 내용을 확인한 뒤 직접 발행해 주세요.");return;}
                string diag;
                var btn=Desktop.PublishButton(target,false,out diag);
                if(btn!=null){Desktop.ClickPublishButton(target,btn);Lock(22,1200,15);Note("전체 자동 · 1차 발행 클릭 ("+diag+") → 최종 발행창 확인 중");}
                else if(DateTime.Now>deadline){AutoPause("전체 자동 일시정지 · 1차 ‘발행’ 버튼을 찾지 못했습니다 ("+diag+"). 직접 발행해 주세요.");}
                else due=DateTime.Now.AddMilliseconds(700);
            }
            else if(job==22){
                EnsureAutoEditor();
                if(!autoPublish.Checked){AutoFinish("자동 발행 옵션이 꺼져 있어 최종 발행을 멈췄습니다. 내용을 확인한 뒤 직접 발행해 주세요.");return;}
                string diag;
                var btn=Desktop.PublishButton(target,true,out diag);
                if(btn!=null){Desktop.ClickPublishButton(target,btn);Lock(23,1800,18);Note("전체 자동 · 최종 발행/확인 클릭 ("+diag+") → 발행 결과 확인 중");return;}
                if(DateTime.Now>deadline){AutoPause("전체 자동 일시정지 · 최종 ‘발행/확인’ 버튼을 찾지 못했습니다 ("+diag+"). 직접 발행해 주세요.");}
                else due=DateTime.Now.AddMilliseconds(700);
            }
            else if(job==23){
                string url=BlogRules.PublishedUrl(Desktop.Address(target),activeBlog);
                if(url!=null){
                    if(current!=null){
                        try{history.Add(current,url);}catch{}
                    }
                    batchDone++;
                    RefreshFilesListOnly();
                    if(batchActive&&batchDone<batchTarget&&files.Items.Count>0){
                        int waitSec=CurrentBatchDelaySec();
                        job=24;
                        due=DateTime.Now.AddSeconds(1);
                        deadline=DateTime.Now.AddSeconds(waitSec);
                        Note("연속 진행: "+batchDone+" / "+batchTarget+"개 완료 · 다음 글 대기 "+waitSec+"초 ("+url+")");
                    }else{
                        string suffix=batchActive?(" · 총 "+batchDone+"개 연속 발행 완료"):"";
                        AutoFinish("전체 자동 발행 완료 · "+url+suffix+" (원본 HTML 보존)");
                    }
                }
                else if(DateTime.Now>deadline){AutoPause("발행 주소를 자동 확인하지 못했습니다. 네이버 블로그 화면에서 발행 완료 여부를 직접 확인하세요.");}
                else due=DateTime.Now.AddMilliseconds(1000);
            }
            else if(job==24){
                double rem=(deadline-DateTime.Now).TotalSeconds;
                if(rem>0){
                    status.Text="연속 진행: "+batchDone+" / "+batchTarget+"개 완료 · 다음 글 대기 "+(int)Math.Ceiling(rem)+"초 (F9 중지)";
                    due=DateTime.Now.AddSeconds(1);
                    return;
                }
                if(files.Items.Count==0){
                    AutoFinish("연속 발행 완료 · 남은 원고가 없습니다. (총 "+batchDone+"개 완료)");
                    return;
                }
                files.SelectedIndex=0;
                LoadSelected();
                if(current==null||image==null){
                    AutoPause("연속 자동 일시정지 · 다음 원고 또는 첫 이미지를 불러오지 못했습니다.");
                    return;
                }
                Desktop.Focus(target);
                string nextAddr=Desktop.Address(target);
                NavigateNewEditor(nextAddr,false);
                Lock(10,900,35);
                Note("연속 자동 ("+(batchDone+1)+"/"+batchTarget+") · 새 글쓰기 여는 중: "+current.Title);
            }
        }
        void Tick(){
            if(ticking)return;ticking=true;
            try{
                if(job==0||job==2||job==13||DateTime.Now<due)return;if(!Desktop.IsWindow(target))throw new Exception("크롬 창이 닫혀 중지했습니다.");
                if(job>=10){TickAuto();return;}
                if(job==1){if(BlogRules.IsEditor(Desktop.Address(target),activeBlog)&&IsEmptyEditor()){Unlock();Note("빈 글쓰기 준비 완료. 제목 또는 본문을 클릭하고 넣기 버튼을 누르세요.");}else if(DateTime.Now>deadline)throw new Exception("빈 편집기를 확인하지 못했습니다. 알림·로그인 창을 직접 확인하세요.");else due=DateTime.Now.AddMilliseconds(600);}
                else if(job==3){
                    if(Desktop.GetForegroundWindow()!=target)throw new Exception("다른 창을 선택해 지도 동작을 중지했습니다.");
                    if(Desktop.FocusPlaceSearch(target)){SubmitMapSearch();Lock(4,1500,15);Note("주소 검색 중: "+CurrentMapAddress());}
                    else if(DateTime.Now>deadline){Unlock();Note("지도 창에서 주소를 직접 검색·선택하고 네이버의 추가를 누른 뒤 지도 확인을 누르세요.");}else due=DateTime.Now.AddMilliseconds(600);
                }
                else if(job==4){
                    if(Desktop.GetForegroundWindow()!=target)throw new Exception("다른 창을 선택해 지도 선택을 중지했습니다.");
                    string diag;
                    if(Desktop.SelectModucomPlace(target,CurrentPlaceName(),CurrentPlaceOrder(),out selectedPlaceRowTop,out diag)){Unlock();Note("지도 선택: "+diag+" — ‘추가’ 후 ‘지도 확인’을 누르세요.");}
                    else if(TryRetryMapEnter()){due=DateTime.Now.AddMilliseconds(1500);}
                    else if(DateTime.Now>deadline){Unlock();Note("지도 선택 실패: "+diag+" — 직접 선택 후 ‘추가’·‘지도 확인’을 누르세요.");}else due=DateTime.Now.AddMilliseconds(800);
                }
            }catch(Exception ex){Stop(ex.Message);}finally{ticking=false;}
        }
        protected override void WndProc(ref Message m){if(m.Msg==0x312&&m.WParam.ToInt32()==9)Stop("F9로 멈췄습니다. 원본과 입력 내용은 보존됩니다.");base.WndProc(ref m);}
    }
    public static class Program{
        [STAThread]public static int Main(string[] args){Desktop.SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);try{var f=new MacroFormV2(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));if(args.Length==1&&args[0]=="--check-ui"){f.Dispose();return 0;}Application.Run(f);return 0;}catch(Exception ex){if(args.Length>0)return 1;MessageBox.Show(ex.Message,"모두컴 블로그 매크로",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}}
    }
}