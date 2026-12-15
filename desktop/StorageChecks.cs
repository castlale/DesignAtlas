using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Data.Sqlite;

namespace DesignAtlas;

internal static partial class Checks
{
    private static MainWindow Hidden(WorkspaceStore db) => new(db,db.Load())
    {
        WindowStartupLocation=WindowStartupLocation.Manual,Left=-2400,ShowActivated=false,ShowInTaskbar=false,
        Width=1320,Height=866
    };

    // This debug child runs in a fresh directory and never opens the production database.
    internal static int Probe(Application app,string directory)
    {
        if(!Path.GetFileName(directory).StartsWith("test-") || Directory.Exists(directory)) return 2;
        using var store=new WorkspaceStore(directory);
        var w=Hidden(store);
        w.ContentRendered+=async (_,_)=>
        {
            var initial=w.CaptureDesk();
            var test=initial with { Favorites=["m-ref01"],Page="工作台",Motion=false };
            w.ApplyDesk(test,test.Materialize());
            var board=w.View.Board;
            var detail=board.Items[3];
            board.Replace(detail with {Note="手臂与镜头",Status=Decision.Keep});
            board.Select(detail.Id);
            w.View.Camera.Center=new Point(125,567);
            w.View.Camera.Scale=1.75;
            w.View.Refresh();
            await Task.Delay(800);
            File.WriteAllText(Path.Combine(directory,"ready"),w.SaveStatus.Content.ToString());
            await Task.Delay(16000);
            app.Shutdown(3);
        };
        return app.Run(w);
    }

    private static async Task VerifyStorage(string output,Action<bool,string> require)
    {
        string directory=Path.Combine(output,"test-"+Guid.NewGuid().ToString("N"));
        var start=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"DesignAtlas.exe"))
        {
            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
            ArgumentList={"--crash-check",directory}
        };
        var mark=Path.Combine(directory,"ready");
        using(var child=Process.Start(start)!)
        {
            try
            {
                for(int i=0;i<200 && !child.HasExited && !File.Exists(mark);i++) await Task.Delay(50);
                require(!child.HasExited && File.Exists(mark) && File.ReadAllText(mark).Contains("已保存"),"child autosaved without close");
            }
            finally
            {
                if(!child.HasExited) child.Kill();
                await child.WaitForExitAsync();
            }
        }
        using var store=new WorkspaceStore(directory);
        SavedDesk recovered=store.Load()!;
        require(recovered.Pieces[3].Note=="手臂与镜头" && recovered.Pieces[3].Status==Decision.Keep &&
            recovered.Pieces[3].Rings.Length==1 && recovered.Favorites.SequenceEqual(["m-ref01"]),"forced exit preserves note, ring, decision and favorite");
        using(var attempt=OpenDuplicate(directory))
            require(attempt==null,"second writer denied");

        var reopened=Hidden(store);
        reopened.Show();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var view=reopened.View;
        var board=view.Board;
        require(view.Camera.Center==new Point(125,567) && view.Camera.Scale==1.75 &&
            board.Current?.Id==recovered.Selection.Single() && reopened.Stage.IsVisible,
            "fresh window restores selection and viewport");
        require(board.Items[2].Image==board.Items[3].Image && !board.Items[3].Image.Missing,
            "restored full and crop share one verified image");
        var backup=store.Backup();
        using(var blocker=new SqliteConnection(new SqliteConnectionStringBuilder{
            DataSource=Path.Combine(directory,"workspace.sqlite3"),Pooling=false}.ToString()))
        {
            blocker.Open();
            using var transaction=blocker.BeginTransaction();
            board.Replace(board.Current! with {Note="临时变更"});
            require(!reopened.FlushDesk(false) && reopened.SaveStatus.Content.ToString()!.Contains("未保存"),
                "write failure visible");
            transaction.Rollback();
        }
        require(store.Load()!.Pieces[3].Note=="手臂与镜头","previous committed data survives failed write");
        require(reopened.FlushDesk(false) && store.Load()!.Pieces[3].Note=="临时变更","retry writes latest edit");
        var other=WorkspaceStore.ReadBackup(backup);
        store.Save(other);
        reopened.ApplyDesk(other,other.Materialize());
        require(board.Current!.Note=="手臂与镜头" && !board.CanUndo,"backup readback and restore");
        reopened.Close();

        var image=recovered.Pieces[2].Image;
        var location=Path.Combine(directory,"原图.png");
        var moved=Path.Combine(directory,"移动后.png");
        File.Copy(image.Path,location);
        var state=recovered with { Pieces=recovered.Pieces.Select(p=>p.Image==image?
            p with {Image=image with {Path=location}}:p).ToArray() };
        File.Move(location,moved);
        var missing=state.Materialize();
        require(missing[2].Image.Missing && missing[3].Image.Missing && missing[3].Note=="手臂与镜头","file move leaves two annotated placeholders");
        File.Copy(recovered.Pieces[1].Image.Path,location);
        var items=state.Materialize();
        require(items[2].Image.Missing && items[3].Image.Missing,"different image at original path rejected");
        var work=new Workspace();
        work.Reset(items,state.Selection);
        bool refused=false;
        try { work.Relink(items[2].Image,Pictures.Read(location)); } catch(InvalidDataException) { refused=true; }
        require(refused,"manual relink refuses changed image");
        work.Relink(items[2].Image,Pictures.Read(moved));
        require(work.Items[2].Image==work.Items[3].Image && !work.Items[3].Image.Missing &&
            work.Items[3].Rings.Length==1 && work.Current!.Note=="手臂与镜头","relink repairs all references");
        var bad=Path.Combine(directory,"bad.sqlite3");
        File.WriteAllText(bad,"invalid");
        bool protectedData=false;
        try { WorkspaceStore.ReadBackup(bad); }
        catch(Exception e) when(WorkspaceStore.Recoverable(e)) { protectedData=true; }
        require(protectedData && store.Load()!.Pieces[3].Note=="手臂与镜头","bad backup rejected without replacing workspace");
    }

    private static WorkspaceStore? OpenDuplicate(string directory)
    {
        try { return new WorkspaceStore(directory); }
        catch(IOException) {return null;}
    }
}
