using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoEQ.Calibration;

public sealed partial class ProfileStore
{
    // Unusable measurement bins can carry NaN outside microphone calibration coverage.
    private static readonly JsonSerializerOptions Json=new() { NumberHandling=JsonNumberHandling.AllowNamedFloatingPointLiterals };
    private readonly string connection;
    static ProfileStore() => SQLitePCL.raw.SetProvider(
        OperatingSystem.IsWindows()
            ? new SQLitePCL.SQLite3Provider_winsqlite3()
            : new SQLitePCL.SQLite3Provider_sqlite3());
    public ProfileStore(string folder)
    {
        Directory.CreateDirectory(folder);
        connection=new SqliteConnectionStringBuilder{DataSource=Path.Combine(folder,"profiles.sqlite3"),Pooling=false}.ToString();
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="""
            CREATE TABLE IF NOT EXISTS profiles (
              id TEXT PRIMARY KEY, name TEXT NOT NULL, created TEXT NOT NULL,
              stage TEXT NOT NULL, version INTEGER NOT NULL, revision INTEGER NOT NULL, payload BLOB NOT NULL
            )
            """;
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var db=new SqliteConnection(connection);
        db.Open();
        return db;
    }

    public ProfileItem[] List()
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT id,name,created,stage FROM profiles ORDER BY created DESC";
        using var rows=cmd.ExecuteReader();
        var result=new List<ProfileItem>();
        while(rows.Read()) result.Add(new(Guid.Parse(rows.GetString(0)),rows.GetString(1),rows.GetString(3),
            DateTimeOffset.Parse(rows.GetString(2),System.Globalization.CultureInfo.InvariantCulture)));
        return result.ToArray();
    }

    public Profile Load(Guid id)
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT version,payload,revision FROM profiles WHERE id=$id";
        cmd.Parameters.AddWithValue("$id",id.ToString());
        using var row=cmd.ExecuteReader();
        if (!row.Read() || row.GetInt32(0)!=1) throw new InvalidDataException("Hồ sơ bị thiếu hoặc không tương thích.");
        var profile=JsonSerializer.Deserialize<Profile>((byte[])row[1],Json);
        if (profile==null || profile.Id!=id || profile.Revision!=row.GetInt32(2))
            throw new InvalidDataException("Tiến độ hồ sơ không hợp lệ.");
        profile.Setup.Validate();
        return profile;
    }

    public void Save(Profile profile)
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText=profile.Revision==0
            ? "INSERT INTO profiles VALUES($id,$name,$created,$stage,1,1,$payload)"
            : "UPDATE profiles SET revision=revision+1,stage=$stage,payload=$payload WHERE id=$id AND revision=$revision AND stage!='Saved'";
        cmd.Parameters.AddWithValue("$id",profile.Id.ToString());
        if (profile.Revision==0)
        {
            cmd.Parameters.AddWithValue("$name",profile.Name);
            cmd.Parameters.AddWithValue("$created",profile.Created.ToUniversalTime().ToString("O"));
        }
        else cmd.Parameters.AddWithValue("$revision",profile.Revision);
        cmd.Parameters.AddWithValue("$stage",profile.Stage);
        cmd.Parameters.AddWithValue("$payload",JsonSerializer.SerializeToUtf8Bytes(profile with {Revision=profile.Revision+1},Json));
        if (cmd.ExecuteNonQuery()!=1) throw new IOException("Tiến độ đã thay đổi hoặc đã hoàn tất. Mở lại hồ sơ.");
        profile.Revision++;
    }
}
