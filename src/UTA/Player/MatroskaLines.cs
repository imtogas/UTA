using System.Text;

namespace UTA.Player;

// Bounded shortcut for indexed, uncompressed Matroska text. Fall back to FFmpeg
// unless every packet declared by the muxer has a unique, verified block.
internal sealed class MatroskaLines(FileStream input,CancellationToken stop)
{
    readonly record struct Element(long Id,long Start,long End);
    int remaining=2_000_000;
    int Byte(){
        int b=input.ReadByte();
        return b<0?throw new EndOfStreamException():b;
    }
    long Vint(bool id=false){
        int b=Byte(),mask=128;
        if(b==0)throw new InvalidDataException();
        while((b&mask)==0)mask>>=1;
        long value=id?b:b&(mask-1);
        for(int bit=128;bit>mask;bit>>=1)value=(value<<8)+(byte)Byte();
        return value;
    }
    Element At(long pos,long limit){
        stop.ThrowIfCancellationRequested();
        if(--remaining<0||pos<0||pos>=limit)throw new InvalidDataException();
        input.Position=pos;
        long id=Vint(true),size=Vint(),start=input.Position;
        if(size>limit-start)throw new InvalidDataException();
        return new(id,start,start+size);
    }
    IEnumerable<Element> Children(Element parent){
        for(long pos=parent.Start;pos<parent.End;){
            var next=At(pos,parent.End);yield return next;
            pos=next.End;
        }
    }
    Element Child(Element e,long id)=>Children(e).First(x=>x.Id==id);
    long Number(Element e){
        if(e.End-e.Start is <1 or >8)throw new InvalidDataException();
        input.Position=e.Start;
        long n=0;
        while(input.Position<e.End)n=checked(n*256+Byte());
        return n;
    }
    string Text(long end){
        long length=end-input.Position;
        if(length is <0 or >1048576)throw new InvalidDataException();
        byte[] bytes=new byte[length];input.ReadExactly(bytes);
        return Encoding.UTF8.GetString(bytes);
    }
    internal static bool TryRead(string path,int stream,int expected,bool ass,SubtitleData data,CancellationToken ct,Action<int>? progress)
    {
        if(expected is <1 or >150000||!path.EndsWith(".mkv",StringComparison.OrdinalIgnoreCase))return false;
        try{
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,4096,FileOptions.RandomAccess);
            var lines=new MatroskaLines(file,ct).Read(stream,expected,ass,progress);
            data.Lines=lines;data.Indexed=true;data.Partial=false;
            return true;
        }catch(Exception e)when(e is not OperationCanceledException and not OutOfMemoryException){
            // Missing offsets, unsupported layouts or stale cue counts require sequential demuxing.
            return false;
        }
    }
    List<SubtitleLine> Read(int stream,int expected,bool ass,Action<int>? progress)
    {
        var segment=At(At(0,input.Length).End,input.Length);
        if(segment.Id!=0x18538067)throw new InvalidDataException();
        var header=Children(segment).Take(16).TakeWhile(e=>e.Id!=0x1F43B675).ToArray();
        var seek=header.First(e=>e.Id==0x114D9B74);
        var index=Children(seek).First(e=>e.Id==0x4DBB&&Number(Child(e,0x53AB))==0x1C53BB6B);
        var cues=At(segment.Start+Number(Child(index,0x53AC)),segment.End);
        if(cues.Id!=0x1C53BB6B||cues.End-cues.Start>64000000)throw new InvalidDataException();
        var info=header.First(e=>e.Id==0x1549A966);
        var scale=Children(info).FirstOrDefault(e=>e.Id==0x2AD7B1);
        double tick=scale.Id==0?.001:Number(scale)/1e9;
        if(tick<=0||tick>1)throw new InvalidDataException();
        var tracks=header.First(e=>e.Id==0x1654AE6B);
        var track=Children(tracks).Where(e=>e.Id==0xAE).ElementAt(stream);
        if(Children(track).Any(e=>e.Id is 0x6D80 or 0x23314F or 0x56AA))throw new InvalidDataException();
        var codec=Child(track,0x86);
        input.Position=codec.Start;
        if(Text(codec.End)!=(ass?"S_TEXT/ASS":"S_TEXT/UTF8"))throw new InvalidDataException();
        long id=Number(Child(track,0xD7));
        var entries=new List<(long Cluster,long Offset,long Time,long Duration)>();
        foreach(var point in Children(cues).Where(e=>e.Id==0xBB)){
            foreach(var p in Children(point).Where(e=>e.Id==0xB7)){
                if(Number(Child(p,0xF7))!=id)continue;
                entries.Add((segment.Start+Number(Child(p,0xF1)),Number(Child(p,0xF0)),Number(Child(point,0xB3)),Number(Child(p,0xB2))));
                if(entries.Count>expected)throw new InvalidDataException();
            }
        }
        if(entries.Count!=expected)throw new InvalidDataException();
        List<SubtitleLine> result=[];
        Element cluster=default;
        long lastCluster=-1,lastBlock=-1,chars=0,clusterTime=0;
        int count=0;
        foreach(var cue in entries.OrderBy(e=>e.Cluster).ThenBy(e=>e.Offset)){
            if(cue.Cluster!=lastCluster){
                lastCluster=cue.Cluster;cluster=At(lastCluster,segment.End);
                if(cluster.Id!=0x1F43B675)throw new InvalidDataException();
                clusterTime=Number(Child(cluster,0xE7));
            }
            var group=At(cluster.Start+cue.Offset,cluster.End);
            if(group.Id!=0xA0||group.Start<=lastBlock)throw new InvalidDataException();
            lastBlock=group.Start;
            var block=Child(group,0xA1);
            input.Position=block.Start;
            if(Vint()!=id)throw new InvalidDataException();
            int relative=unchecked((short)((Byte()<<8)|Byte()));
            if((Byte()&6)!=0||clusterTime+relative!=cue.Time)throw new InvalidDataException();
            var line=SubtitleReader.Plain(Text(block.End),ass);
            chars+=line.Length;
            if(chars>16000000)throw new InvalidDataException();
            if(line.Length>0)result.Add(new(cue.Time*tick,(cue.Time+cue.Duration)*tick,line));
            if(++count%32==0)progress?.Invoke(count*100/expected);
        }
        return result.OrderBy(x=>x.Start).ToList();
    }
}
