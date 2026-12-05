using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class ImageWidget : SuitePanel
{
    private const int Step=80, CompactWidth=160, ImageTop=4, EmptyHeight=54;
    private const string ExpandedPositionKey="ExpandedPosition";
    private readonly string[] units={"Secondes","Minutes","Heures"};
    private readonly int[] unitsInSeconds={1,60,3600};
    private Uri url;
    private Bitmap bitmap;
    private CancellationTokenSource download;
    private string status="";
    private int compactWidth=CompactWidth,expandedWidth=320,panelWidth=154,panelHeight=EmptyHeight;
    private bool expanded,compactOriginal,originalSize;
    private bool UseOriginalSize { get {return expanded?originalSize:compactOriginal;} }
    private Point? compactPosition,expandedPosition;
    private RectangleF imageBounds;
    private bool anchored;
    private int intervalValue=1,intervalUnit=2,anchorMinute;
    private DateTime anchorDate=DateTime.Today;
    private DateTime next=DateTime.MinValue;

    public ImageWidget(WidgetInstance instance):base(instance,"Gadget Image",664)
    {
        anchorMinute=(int)DateTime.Now.TimeOfDay.TotalMinutes;
        Initialize(0,redrawOnTick:false);
        compactPosition=Location;
        ResizeImage();
    }

    private DateTime Clock { get {return anchored?DateTime.Now:DateTime.UtcNow;} }

    private void SetNext()
    {
        DateTime now=Clock;
        TimeSpan interval=TimeSpan.FromSeconds(intervalValue*unitsInSeconds[intervalUnit]);
        next=anchored?ImageRefreshSchedule.Next(now,anchorDate.AddMinutes(anchorMinute),interval):now+interval;
    }

    protected override void UpdateSample()
    {
        if(url==null||download!=null||Clock<next)return;
        SetNext();
        RefreshImage();
    }

    private async void RefreshImage()
    {
        if(url==null||download!=null)return;
        var source=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        download=source;
        Uri requested=url;
        status="Actualisation de l’image…";
        RefreshPanel();
        Bitmap fresh=null;
        try
        {
            fresh=await Task.Run(()=>ImageDownload.Read(requested,source.Token),source.Token);
            if(IsDisposed||download!=source)return;
            if(bitmap!=null)bitmap.Dispose();
            bitmap=fresh;
            fresh=null;
            status="";
            ResizeImage();
        }
        catch(Exception error)
        {
            if(!IsDisposed&&download==source)
            {
                System.Diagnostics.Debug.WriteLine(error.GetType().Name);
                status="Impossible d’actualiser l’image.";
            }
        }
        finally
        {
            if(fresh!=null)fresh.Dispose();
            if(download==source)
            {
                download=null;
                if(!IsDisposed)RefreshPanel();
            }
            source.Dispose();
        }
    }

    private int MaxWidth()
    {
        Size work=LogicalWorkArea;
        int maximum=work.Width;
        if(bitmap!=null)
        {
            double fitting=(work.Height-ImageTop)*(double)bitmap.Width/bitmap.Height+
                2*LayeredWidget.HaloRadius;
            maximum=(int)Math.Min(maximum,fitting);
        }
        return Math.Max(Step,maximum/Step*Step);
    }

    private void ResizeImage()
    {
        const int halo=2*LayeredWidget.HaloRadius;
        Size work=LogicalWorkArea;
        bool native=UseOriginalSize&&bitmap!=null;
        int windowWidth=expanded?Math.Min(expandedWidth,MaxWidth()):Math.Min(compactWidth,LogicalWorkArea.Width/Step*Step);
        windowWidth=Math.Max(Step,windowWidth);

        if(bitmap==null)
        {
            panelWidth=windowWidth-halo;
            panelHeight=EmptyHeight;
            imageBounds=RectangleF.Empty;
        }
        else
        {
            float heightLimit=Math.Max(1,work.Height-ImageTop);
            float widthLimit=native?Math.Max(1,work.Width-halo):windowWidth-halo;
            float scale=Math.Min(widthLimit/bitmap.Width,heightLimit/bitmap.Height);
            if(native)scale=Math.Min(scale,1f/PanelScale);
            float drawWidth=bitmap.Width*scale, drawHeight=bitmap.Height*scale;
            panelWidth=native?(int)Math.Ceiling(drawWidth):windowWidth-halo;
            panelHeight=ImageTop+(int)Math.Ceiling(drawHeight);
            imageBounds=new RectangleF((panelWidth-drawWidth)/2,ImageTop,drawWidth,drawHeight);
        }
        ChangePanelSize(panelWidth+halo,panelHeight);
        FitPanelToScreen();
    }

    protected override bool IsButton(Point point)
    {
        return bitmap!=null&&imageBounds.Contains(point.X,point.Y);
    }

    protected override void ClickAt(Point point)
    {
        SwitchView(!expanded);
    }

    private void SwitchView(bool showExpanded)
    {
        if(expanded!=showExpanded)
        {
            if(showExpanded&&!expandedPosition.HasValue)
            {
                expandedPosition=Location;
                Instance.SavePosition(Location,ExpandedPositionKey);
            }
            expanded=showExpanded;
            Point? target=expanded?expandedPosition:compactPosition;
            if(target.HasValue)Location=target.Value;
        }
        ResizeImage();
        RefreshPanel();
    }

    protected override void SavePlacement()
    {
        if(expanded)
        {
            expandedPosition=Location;
            Instance.SavePosition(Location,ExpandedPositionKey);
        }
        else
        {
            compactPosition=Location;
            base.SavePlacement();
        }
    }

    private void ChooseSize(bool second,int width,bool original)
    {
        if(second)
        {
            expandedWidth=width;
            originalSize=original;
        }
        else
        {
            compactWidth=width;
            compactOriginal=original;
        }
        if(expanded==second)
        {
            ResizeImage();
            RefreshPanel();
        }
    }

    protected override void Draw(Graphics g)
    {
        if(bitmap==null)
        {
            Header(g,"IMAGE",panelWidth-3);
            Label(g,status.Length>0?status:"Configurer le lien de l’image",Small,Muted,
                new Rectangle(4,23,panelWidth-8,20));
            return;
        }

        bool native=UseOriginalSize;
        g.InterpolationMode=native&&Math.Abs(imageBounds.Width*PanelScale-bitmap.Width)<0.01f
            ?InterpolationMode.NearestNeighbor:InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.DrawImage(bitmap,imageBounds);
        if(status=="Impossible d’actualiser l’image.")
        {
            g.FillRectangle(Brushes.Black,panelWidth-14,ImageTop,14,14);
            Label(g,"!",Small,Red,new Rectangle(panelWidth-11,ImageTop,8,14));
        }
    }

    protected override void AddMenu(ToolStripItemCollection items)
    {
        var link=new ToolStripMenuItem("Lien direct de l’image…");
        link.Click+=delegate { BeginInvoke(new Action(EditUrl)); };
        items.Add(link);
        items.Add(SizeMenu(false));
        items.Add(SizeMenu(true));
        var schedule=new ToolStripMenuItem("Actualisation automatique…");
        schedule.Click+=delegate { BeginInvoke(new Action(EditSchedule)); };
        items.Add(schedule);
        var refresh=new ToolStripMenuItem("Actualiser l’image") {Enabled=url!=null&&download==null};
        refresh.Click+=delegate { RefreshImage(); };
        items.Add(refresh);
    }

    private ToolStripMenuItem SizeMenu(bool second)
    {
        var sizes=new ToolStripMenuItem(second?"Taille 2":"Taille 1");
        int selected=second?expandedWidth:compactWidth;
        bool original=second?originalSize:compactOriginal;
        string nativeLabel=UiText.T("Taille originale");
        if(bitmap!=null)nativeLabel+=" ("+bitmap.Width+" × "+bitmap.Height+")";
        Choice(sizes.DropDownItems,nativeLabel,original,delegate {ChooseSize(second,selected,true);});
        sizes.DropDownItems.Add(new ToolStripSeparator());
        int maximum=Math.Max(selected,LogicalWorkArea.Width/Step*Step);
        for(int w=Step;w<=maximum;w+=Step)
        {
            int value=w;
            Choice(sizes.DropDownItems,w+" px",!original&&selected==w,delegate {ChooseSize(second,value,false);});
        }
        return sizes;
    }

    private void StopDownload()
    {
        CancellationTokenSource current=download;
        download=null;
        if(current!=null)current.Cancel();
    }

    private Form Dialog(string title,int height)
    {
        return new Form{Text=UiText.T(title),Font=SystemFonts.MessageBoxFont,FormBorderStyle=FormBorderStyle.FixedDialog,
            ClientSize=new Size(398,height),ShowInTaskbar=false,StartPosition=FormStartPosition.CenterParent,
            MinimizeBox=false,MaximizeBox=false,TopMost=TopMost};
    }

    private static void Buttons(Form dialog,Action accept)
    {
        int baseline=dialog.ClientSize.Height-36;
        var ok=new Button{Text="OK",Bounds=new Rectangle(214,baseline,82,25)};
        ok.Click+=delegate {accept();};
        var cancel=new Button{Text=UiText.T("Annuler"),DialogResult=DialogResult.Cancel,
            Bounds=new Rectangle(306,baseline,82,25)};
        dialog.Controls.Add(ok);
        dialog.Controls.Add(cancel);
        dialog.AcceptButton=ok;
        dialog.CancelButton=cancel;
    }

    private void EditUrl()
    {
        using(Form dialog=Dialog("Lien direct de l’image…",107))
        {
            var field=new TextBox{Text=url==null?"":url.AbsoluteUri,MaxLength=8192,
                Bounds=new Rectangle(10,34,378,23)};
            dialog.Controls.Add(new Label{Text=UiText.T("Adresse HTTP ou HTTPS"),AutoSize=true,Location=new Point(10,12)});
            dialog.Controls.Add(field);
            dialog.ActiveControl=field;
            Buttons(dialog,delegate
            {
                Uri candidate=null;
                string value=field.Text.Trim();
                if(value.Length>0&&!ImageDownload.TryUrl(value,out candidate))
                {
                    MessageBox.Show(dialog,UiText.T("Saisis un lien HTTP ou HTTPS valide."),dialog.Text,
                        MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    return;
                }
                if(!Equals(url,candidate))
                {
                    StopDownload();
                    if(bitmap!=null)bitmap.Dispose();
                    bitmap=null;
                    status="";
                    url=candidate;
                    next=DateTime.MinValue;
                    Persist();
                    ResizeImage();
                }
                dialog.DialogResult=DialogResult.OK;
            });
            if(dialog.ShowDialog(this)==DialogResult.OK)
            {
                UpdateSample();
                RefreshPanel();
            }
        }
    }

    private void EditSchedule()
    {
        using(Form dialog=Dialog("Actualisation automatique…",150))
        {
            var regular=new RadioButton{Text=UiText.T("Par intervalle"),AutoEllipsis=true,
                Bounds=new Rectangle(10,8,290,24),Checked=!anchored};
            var exact=new RadioButton{Text=UiText.T("À partir d’une heure précise"),AutoEllipsis=true,
                Bounds=new Rectangle(10,34,290,24),Checked=anchored};
            var time=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="HH:mm",ShowUpDown=true,
                Value=DateTime.Today.AddMinutes(anchorMinute),Enabled=anchored,Bounds=new Rectangle(305,35,83,23)};
            var every=new Label{Text=UiText.T("Intervalle"),Bounds=new Rectangle(10,75,170,20)};
            var amount=new NumericUpDown{Minimum=1,Maximum=999,Value=intervalValue,
                Bounds=new Rectangle(191,72,61,23)};
            var unit=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(262,72,126,23)};
            foreach(string name in units)unit.Items.Add(UiText.T(name));
            unit.SelectedIndex=intervalUnit;
            exact.CheckedChanged+=delegate {time.Enabled=exact.Checked;};
            dialog.Controls.AddRange(new Control[]{regular,exact,time,every,amount,unit});
            Buttons(dialog,delegate
            {
                int newMinute=(int)time.Value.TimeOfDay.TotalMinutes;
                bool resetAnchor=(!anchored&&exact.Checked)||newMinute!=anchorMinute;
                anchored=exact.Checked;
                anchorMinute=newMinute;
                if(resetAnchor)anchorDate=DateTime.Today;
                intervalValue=(int)amount.Value;
                intervalUnit=unit.SelectedIndex;
                SetNext();
                Persist();
                dialog.DialogResult=DialogResult.OK;
            });
            dialog.ShowDialog(this);
        }
    }

    protected override void LoadSettings(RegistryKey key)
    {
        ImageDownload.TryUrl(key.GetValue("Url") as string,out url);
        int legacy=ReadNumber(key,"Width",320,80,16320);
        int loadedWidth=ReadNumber(key,"ExpandedWidth",legacy==CompactWidth?320:legacy,80,16320);
        expandedWidth=loadedWidth/Step*Step;
        compactWidth=ReadNumber(key,"CompactWidth",CompactWidth,80,16320)/Step*Step;
        compactOriginal=Equals(key.GetValue("CompactOriginal"),1);
        originalSize=Equals(key.GetValue("OriginalSize"),1);
        object position=key.GetValue(ExpandedPositionKey);
        if(position is long)expandedPosition=WidgetInstance.DecodePosition((long)position);
        anchored=Equals(key.GetValue("Anchored"),1);
        intervalValue=ReadNumber(key,"Interval",1,1,999);
        intervalUnit=ReadNumber(key,"IntervalUnit",2,0,2);
        anchorMinute=ReadNumber(key,"AnchorMinute",anchorMinute,0,1439);
        object ticks=key.GetValue("AnchorDate");
        if(ticks is long && (long)ticks>=DateTime.MinValue.Ticks && (long)ticks<=DateTime.MaxValue.Date.Ticks)
            anchorDate=new DateTime((long)ticks,DateTimeKind.Local).Date;
    }

    private static int ReadNumber(RegistryKey key,string name,int fallback,int min,int max)
    {
        object value=key.GetValue(name);
        return value is int&&(int)value>=min&&(int)value<=max?(int)value:fallback;
    }

    private void Persist()
    {
        try
        {
            using(var key=Registry.CurrentUser.CreateSubKey(Instance.SettingsKey))
                if(key!=null)SaveSettings(key);
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        catch(System.Security.SecurityException){}
    }

    protected override void SaveSettings(RegistryKey key)
    {
        key.SetValue("Url",url==null?"":url.AbsoluteUri);
        key.SetValue("CompactWidth",compactWidth);
        key.SetValue("CompactOriginal",compactOriginal?1:0);
        key.SetValue("ExpandedWidth",expandedWidth);
        key.SetValue("OriginalSize",originalSize?1:0);
        key.SetValue("Anchored",anchored?1:0);
        key.SetValue("Interval",intervalValue);
        key.SetValue("IntervalUnit",intervalUnit);
        key.SetValue("AnchorMinute",anchorMinute);
        key.SetValue("AnchorDate",anchorDate.Ticks,RegistryValueKind.QWord);
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            StopDownload();
            if(bitmap!=null){bitmap.Dispose();bitmap=null;}
        }
        base.Dispose(disposing);
    }
}
