using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesignAtlas;

public partial class MainWindow
{
    private sealed record Dictation(TextBox Box,Button Mic,Border Frame,Grid Panel,TextBlock Status,
        ProgressBar Level,Button Cancel,string Label)
    {
        internal Action? Stop;
        internal bool Held;
        internal CancellationTokenSource? Pending;
    }
    private Dictation? activeVoice;
    private Task<VoiceEngine>? recognition;
    private readonly SemaphoreSlim decodeLock=new(1,1);
    private string voiceFolder=VoicePack.Folder;
#if DEBUG
    internal float[]? VoiceFixture;
    internal string TestVoiceFolder {set=>voiceFolder=value;}
    internal bool VoiceBusy=>activeVoice!=null;
#endif

    private void AddVoice(ReviewExchange session,TextBox box,Border frame,Grid shell,string title)
    {
        box.Margin=new Thickness(0,0,40,0);
        var mic=Control("");
        mic.HorizontalAlignment=HorizontalAlignment.Right;
        mic.VerticalAlignment=VerticalAlignment.Center;
        mic.Padding=new Thickness(0);
        mic.Width=34;mic.Height=36;
        mic.Margin=new Thickness(0,0,5,0);
        mic.Background=Brushes.Transparent;
        var icon=new System.Windows.Shapes.Path{
            Data=Geometry.Parse("M 8,4 A 3,3 0 0 1 14,4 L 14,10 A 3,3 0 0 1 8,10 Z M 4.5,9.5 A 6.5,6.5 0 0 0 17.5,9.5 M 11,16 V 20 M 8,20 H 14"),
            Stroke=ReviewPeach,StrokeThickness=1.7,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            Margin=new Thickness(0,0,4,0)};
        mic.Content=icon;
        mic.ToolTip="语音输入   ·   点击开始，再点停止。也可在输入框按住 F8 说话，松开转写。";
        AutomationProperties.SetName(mic,"语音输入 · "+title);
        var panel=new Grid{Background=Surface.Solid("#333438"),Visibility=Visibility.Collapsed,Margin=new Thickness(1)};
        var row=new DockPanel{Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        var cancel=Control("取消",CancelVoice);
        cancel.ToolTip="放弃本段语音  Esc";
        cancel.FontSize=13;cancel.Background=Brushes.Transparent;
        cancel.Padding=new Thickness(5,6,5,6);cancel.Margin=new Thickness(2,0,3,0);
        DockPanel.SetDock(cancel,Dock.Right);row.Children.Add(cancel);
        var status=new TextBlock{Foreground=Ivory,FontSize=14,VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis};
        DockPanel.SetDock(status,Dock.Left);row.Children.Add(status);
        var level=new ProgressBar{Height=4,Maximum=1,Foreground=ReviewPeach,Background=Surface.Solid("#57585D"),
            BorderThickness=new Thickness(0),Margin=new Thickness(10,0,6,0),VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(level);panel.Children.Add(row);
        panel.Margin=new Thickness(1,1,40,1);
        shell.Children.Add(panel);shell.Children.Add(mic);
        var voice=new Dictation(box,mic,frame,panel,status,level,cancel,title);
        mic.Click+=(_,_)=>{
            if(activeVoice==voice)voice.Stop?.Invoke();
            else if(activeVoice==null)BeginVoice(false);
        };
        void BeginVoice(bool held)
        {
            if(session!=review || !box.IsVisible || closeSource!=null || activeVoice!=null)return;
            voice.Held=held;
            _=Dictate(session,voice,icon);
        }
        box.PreviewKeyDown+=(_,e)=>{
            if(e.Key!=Key.F8 || Keyboard.Modifiers!=ModifierKeys.None)return;
            e.Handled=true;
            if(!e.IsRepeat)BeginVoice(true);
        };
        box.Unloaded+=(_,_)=>{if(activeVoice==voice)CancelVoice();};
    }

    private void CancelVoice()
    {
        if(activeVoice is not {} voice)return;
        voice.Pending?.Cancel();
        voice.Stop?.Invoke();
    }
    private void VoiceKeysUp(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.F8 && activeVoice is {Held:true} v){v.Stop?.Invoke();e.Handled=true;}
    }
    private bool VoiceKeysDown(KeyEventArgs e)
    {
        if(activeVoice==null)return false;
        if(e.Key==Key.Escape)CancelVoice();
        else if(e.Key is Key.Return or Key.Space && !e.IsRepeat)
        {
            if(activeVoice.Cancel.IsKeyboardFocused)CancelVoice();
            else activeVoice.Stop?.Invoke();
        }
        if(e.Key!=Key.System)e.Handled=true;
        return true;
    }

    private async Task Dictate(ReviewExchange session,Dictation voice,System.Windows.Shapes.Path icon)
    {
        var (box,mic,frame,panel,status,level,_,label)=voice;
        var tip=mic.ToolTip;
        var previous=box.Text;
        using var pending=new CancellationTokenSource();
        voice.Pending=pending;
        activeVoice=voice;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(70)};
        string? notice=null;
        bool refocus=true;
        try
        {
            RefreshSend(session);
            box.BringIntoView();
            box.IsReadOnly=true;
            frame.BorderBrush=ReviewPeach;
            panel.Visibility=Visibility.Visible;
            level.Visibility=Visibility.Hidden;
            status.Text="准备语音输入";
            var cancel=pending.Token;
            if(!VoiceEngine.Present(voiceFolder))
            {
                mic.IsEnabled=false;
                if(MessageBox.Show(this,"首次使用需从 GitHub 下载 SenseVoice 中文语音包（约 163 MB）。\n录音仅在本机处理。安装后请再点麦克风开始。",
                    "安装本地语音包",MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return;
                status.Text="下载中 0%";
                pending.CancelAfter(TimeSpan.FromMinutes(12));
                await VoicePack.Install(voiceFolder,new Progress<int>(n=>status.Text=$"下载中 {n}%"),cancel);
                notice="语音包已就绪，再点麦克风开始。";
                return;
            }
            if(recognition==null || recognition.IsFaulted)recognition=Task.Run(()=>new VoiceEngine(voiceFolder));
#if DEBUG
            using var source=VoiceFixture!=null?new VoiceCapture(VoiceFixture):new VoiceCapture();
#else
            using var source=new VoiceCapture();
#endif
            bool stopping=false;
            void Stop()
            {
                if(stopping)return;
                stopping=true;
                timer.Stop();
                voice.Stop=null;
                mic.IsEnabled=false;
                status.Text="正在转写…";
                level.Visibility=Visibility.Hidden;
                try{source.Stop();}catch(Exception){pending.Cancel();}
            }
            var watch=Stopwatch.StartNew();
            void Meter()
            {
                status.Text=$"录音中  {watch.Elapsed:mm\\:ss}";
                level.Value=Math.Min(1,Math.Sqrt(source.Peak));
                if(source.Full || watch.Elapsed.TotalSeconds>=VoiceEngine.MaxSeconds)Stop();
            }
            source.Start();
            voice.Stop=Stop;
            mic.Content=new Border{Background=Ivory,Width=12,Height=12,CornerRadius=new CornerRadius(2)};
            mic.Background=Accent;
            mic.ToolTip="停止并转写   ·   最长 2 分钟";
            AutomationProperties.SetName(mic,"停止录音 · "+label);
            level.Visibility=Visibility.Visible;
            timer.Tick+=(_,_)=>Meter();
            timer.Start();
            Meter();
            float[] audio=await source.Finished.WaitAsync(cancel);
            Stop();
            cancel.ThrowIfCancellationRequested();
            var engine=await recognition.WaitAsync(cancel);
            await decodeLock.WaitAsync(cancel);
            string text;
            try{text=await Task.Run(()=>engine.Decode(audio,cancel),cancel);}
            finally{decodeLock.Release();}
            cancel.ThrowIfCancellationRequested();
            if(review!=session || !box.IsVisible || closeSource!=null || box.Text!=previous || section!="选稿")return;
            if(text.Length==0){notice="没听清，请靠近麦克风再试。";return;}
            if(text.Length+previous.Length>box.MaxLength)
            {
                ShowOverflow(text,box.MaxLength-previous.Length);
                return;
            }
            box.IsReadOnly=false;
            box.BeginChange();
            try{box.AppendText(text);box.CaretIndex=box.Text.Length;box.ScrollToEnd();}
            finally{box.EndChange();}
        }
        catch(OperationCanceledException){refocus=false;}
        catch(Exception ex)
        {
            notice=ex switch{
                InvalidDataException=>ex.Message,
                IOException or System.Net.Http.HttpRequestException or UnauthorizedAccessException=>"语音包不可用，请检查网络与目录权限。",
                System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception=>"请检查默认麦克风和 Windows 麦克风权限。",
                _=>"无法使用语音输入。原文字已保留。"
            };
            frame.ToolTip=notice;
        }
        finally
        {
            timer.Stop();
            voice.Pending=null;
            voice.Stop=null;
            activeVoice=null;
            mic.Content=icon;
            mic.ToolTip=tip;
            mic.IsEnabled=true;
            mic.Background=Brushes.Transparent;
            AutomationProperties.SetName(mic,"语音输入 · "+label);
            panel.Visibility=Visibility.Collapsed;
            box.IsReadOnly=false;
            frame.BorderBrush=Brushes.Transparent;
            if(review==session && section=="选稿" && box.IsVisible)
            {
                RefreshSend(session);
                if(refocus && IsActive)box.Focus();
                if(notice!=null && feedbackHint!=null){feedbackHint.Text=notice;feedbackHint.ToolTip=notice;}
            }
        }
    }
    private void ShowOverflow(string text,int remaining)
    {
        var stack=new DockPanel{Margin=new Thickness(16)};
        var message=new TextBlock{Text=$"还可输入 {remaining} 字，本次结果没有写入。可选中需要的文字复制。",Margin=new Thickness(0,0,0,12)};
        DockPanel.SetDock(message,Dock.Top);stack.Children.Add(message);
        stack.Children.Add(new TextBox{IsReadOnly=true,Text=text,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        new Window{Title="语音输入超出上限",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=540,Height=270,Content=stack}.ShowDialog();
    }
}
