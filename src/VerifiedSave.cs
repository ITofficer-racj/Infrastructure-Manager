using MySqlConnector;
using System.Text.Json.Nodes;

// A write, its read-back and the activity entry succeed or roll back together.
public sealed class VerifiedSave(MySqlConnection db,string actor) : IDisposable {
    readonly MySqlTransaction tx=db.BeginTransaction();
    public MySqlCommand Query(string sql,params object[] values){
        var cmd=Store.Cmd(db,sql,values);
        cmd.Transaction=tx;
        return cmd;
    }
    public void Commit(string action,int id){
        using var audit=Query("INSERT INTO imgr_events(actor,action_name,subject_id) VALUES (@p0,@p1,@p2)",actor,action,id);
        if(audit.ExecuteNonQuery()!=1)throw new InvalidOperationException("Activity write failed.");
        tx.Commit();
    }
    public int? Record(ref int id,int version,string json,string? kind,string? action=null){
        bool adding=id==0;
        string table=kind==null?"imgr_servers":"imgr_assets";
        if(adding){
            using var create=kind==null
                ? Query("INSERT INTO imgr_servers(body,modified_by) VALUES(@p0,@p1)",json,actor)
                : Query("INSERT INTO imgr_assets(body,modified_by,kind) VALUES(@p0,@p1,@p2)",json,actor,kind);
            if(create.ExecuteNonQuery()!=1)throw new InvalidOperationException("Insert failed.");
            id=checked((int)create.LastInsertedId);
        }else{
            using var edit=Query($"UPDATE {table} SET body=@p0,modified_by=@p1,version_no=version_no+1,modified_at=UTC_TIMESTAMP() WHERE id=@p2 AND version_no=@p3 AND archived=0",json,actor,id,version);
            if(edit.ExecuteNonQuery()!=1)return null;
        }
        int expected=adding?1:version+1;
        using var read=Query($"SELECT body FROM {table} WHERE id=@p0 AND version_no=@p1 AND archived=0",id,expected);
        if(read.ExecuteScalar() is not string stored || !JsonNode.DeepEquals(JsonNode.Parse(json),JsonNode.Parse(stored)))
            throw new InvalidOperationException("Record verification failed.");
        Commit(action??(adding?"Added ":"Edited ")+(kind??"server"),id);
        return expected;
    }
    public void Dispose()=>tx.Dispose();
}
