using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using Microsoft.Data.Sqlite;

namespace DesignAtlas;

// Store only data. WPF images and transient gesture state stay in the window.
internal readonly record struct Box(double X, double Y, double W, double H)
{
    internal Box(Rect r) : this(r.X,r.Y,r.Width,r.Height) { }
    internal Rect Rect(bool normalized)
    {
        if (!double.IsFinite(X+Y+W+H) || W<=0 || H<=0 ||
            normalized && (X<-.000001 || Y<-.000001 || X+W>1.000001 || Y+H>1.000001))
            throw new InvalidDataException("画布坐标无效。");
        return new Rect(X,Y,W,H);
    }
}

internal record SavedPiece(Guid Id, string Title, ImageRef Image, Box Frame, Box Source,
    Box[] Rings, string Note, Decision Status)
{
    internal static SavedPiece From(Piece p) => new(p.Id,p.Title,p.Image.File,new(p.Frame),
        new(p.Source),p.Rings.Select(r=>new Box(r)).ToArray(),p.Note,p.Status);
}

internal record Draft(Guid Id,string Text);

internal record SavedDesk(SavedPiece[] Pieces, Guid[] Selection, double CenterX, double CenterY,
    double Scale, string[] Favorites, string Page, string? StudyId, int Category, bool Motion,
    bool Light, Draft? Draft)
{
    internal void Validate()
    {
        if(Pieces==null || Selection==null || Favorites==null || Page==null ||
           Favorites.Any(s=>s==null) || !double.IsFinite(Scale+CenterX+CenterY) ||
           Scale is <.015 or >48 || Category is <0 or >1099)
            throw new InvalidDataException("工作区信息不完整。");
        var ids=new HashSet<Guid>();
        foreach(var p in Pieces)
        {
            if (p==null || !ids.Add(p.Id) || p.Id==Guid.Empty || p.Image==null ||
                p.Title==null || p.Note==null || p.Rings==null || !Enum.IsDefined(p.Status) ||
                p.Image.Width<=0 || p.Image.Height<=0 || string.IsNullOrEmpty(p.Image.Path) ||
                p.Image.Hash?.Length!=64 || !p.Image.Hash.All(Uri.IsHexDigit))
                throw new InvalidDataException("作品或原图记录不完整。");
            p.Frame.Rect(false);
            p.Source.Rect(true);
            foreach(var ring in p.Rings) ring.Rect(true);
        }
        if(Selection.Any(id=>!ids.Contains(id)) ||
           Draft!=null && (Draft.Text==null || !ids.Contains(Draft.Id)))
            throw new InvalidDataException("选区或批注对应的作品不存在。");
    }

    internal List<Piece> Materialize()
    {
        Validate();
        var cache=new Dictionary<ImageRef,Picture>();
        var result=new List<Piece>();
        foreach(var item in Pieces)
        {
            if(!cache.TryGetValue(item.Image,out var source))
            {
                try
                {
                    if(!Path.IsPathFullyQualified(item.Image.Path) || new Uri(item.Image.Path).IsUnc)
                        throw new InvalidDataException("请手动关联本机文件。");
                    source=Pictures.Read(item.Image.Path,item.Image.Hash);
                }
                catch(Exception ex) when (WorkspaceStore.Recoverable(ex))
                {
                    source=new Picture(item.Image,null);
                }
                cache.Add(item.Image,source);
            }
            result.Add(new Piece(item.Title,source,item.Frame.Rect(false))
            {
                Id=item.Id, Source=item.Source.Rect(true), Status=item.Status, Note=item.Note,
                Rings=item.Rings.Select(r=>r.Rect(true)).ToArray()
            });
        }
        return result;
    }
}

internal sealed class WorkspaceStore : IDisposable
{
    private readonly FileStream lease;
    private readonly SqliteConnection db;
    private string? committed;
    internal string DirectoryPath { get; }
    internal string BackupDirectory => Path.Combine(DirectoryPath,"Backups");

    internal static bool Recoverable(Exception ex) => ex is SqliteException or IOException or
        UnauthorizedAccessException or InvalidDataException or JsonException or NotSupportedException or
        ArgumentException or FormatException or System.Runtime.InteropServices.COMException;

    internal WorkspaceStore(string directory)
    {
        DirectoryPath=directory;
        Directory.CreateDirectory(directory);
        // Keep a single writer for the entire session, not just while a transaction runs.
        lease=AcquireLease(Path.Combine(directory,"session.lock"));
        try
        {
            var path=Path.Combine(directory,"workspace.sqlite3");
            bool fresh=!File.Exists(path) || new FileInfo(path).Length==0;
            db=Connect(path,SqliteOpenMode.ReadWriteCreate);
            using var setup=db.CreateCommand();
            setup.CommandText="PRAGMA synchronous=FULL;";
            setup.ExecuteNonQuery();
            if(fresh)
            {
                using var transaction=db.BeginTransaction();
                setup.Transaction=transaction;
                setup.CommandText="""
                    CREATE TABLE desk (id INTEGER PRIMARY KEY CHECK(id=1), body TEXT NOT NULL, sha TEXT NOT NULL);
                    PRAGMA user_version=1;
                    """;
                setup.ExecuteNonQuery();
                transaction.Commit();
            }
        }
        catch { db?.Dispose();lease.Dispose();throw; }
    }

    private static FileStream AcquireLease(string file)
    {
        // An abruptly terminated window can leave the OS closing handles briefly.
        for(int attempt=0;;attempt++)
        {
            try { return new FileStream(file,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None); }
            catch(IOException ex) when ((ex.HResult & 0xffff)==32 && attempt<8)
            { Thread.Sleep(45); }
        }
    }

    private static SqliteConnection Connect(string path,SqliteOpenMode mode)
    {
        var connection=new SqliteConnection(new SqliteConnectionStringBuilder
            {DataSource=path,Pooling=false,Mode=mode,DefaultTimeout=1}.ToString());
        try {connection.Open();return connection;}
        catch {connection.Dispose();throw;}
    }

    private static string Hash(string body) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
    private static SavedDesk? Read(SqliteConnection connection)
    {
        using var command=connection.CreateCommand();
        command.CommandText="PRAGMA user_version";
        if(Convert.ToInt32(command.ExecuteScalar())!=1) throw new InvalidDataException("不支持该工作区版本。");
        command.CommandText="PRAGMA quick_check";
        if(!Equals(command.ExecuteScalar(),"ok")) throw new InvalidDataException("工作区完整性检查失败。");
        command.CommandText="SELECT body,sha FROM desk WHERE id=1";
        using var reader=command.ExecuteReader();
        if(!reader.Read()) return null;
        var body=reader.GetString(0);
        if(reader.GetString(1)!=Hash(body)) throw new InvalidDataException("工作区校验未通过。");
        var desk=JsonSerializer.Deserialize<SavedDesk>(body) ?? throw new InvalidDataException("工作区为空。");
        desk.Validate();
        return desk;
    }

    internal SavedDesk? Load()
    {
        var data=Read(db);
        committed=data==null?null:JsonSerializer.Serialize(data);
        return data;
    }

    internal void Save(SavedDesk data)
    {
        data.Validate();
        string body=JsonSerializer.Serialize(data);
        if(body==committed) return;
        using var transaction=db.BeginTransaction();
        using var command=db.CreateCommand();
        command.Transaction=transaction;
        command.CommandText="INSERT OR REPLACE INTO desk(id,body,sha) VALUES(1,$body,$hash)";
        command.Parameters.AddWithValue("$body",body);
        command.Parameters.AddWithValue("$hash",Hash(body));
        command.ExecuteNonQuery();
        transaction.Commit();
        committed=body;
    }

    internal static SavedDesk ReadBackup(string path)
    {
        using var connection=Connect(path,SqliteOpenMode.ReadOnly);
        return Read(connection) ?? throw new InvalidDataException("备份中没有画布。");
    }

    internal string Backup()
    {
        Directory.CreateDirectory(BackupDirectory);
        string path=Path.Combine(BackupDirectory,$"DesignAtlas-{DateTime.Now:yyyyMMdd-HHmmss-fff}.sqlite3");
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var dest=Connect(tmp,SqliteOpenMode.ReadWriteCreate)) db.BackupDatabase(dest);
            ReadBackup(tmp);
            File.Move(tmp,path);
            return path;
        }
        finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }

    public void Dispose()
    {
        db.Dispose();
        lease.Dispose();
    }
}
