using System.Globalization;

namespace PlayerNavManager.Navigation;

internal static class ObjParser
{
    internal static Source Load(string path)
    {
        var vertices=new List<float>();
        var faces=new List<int>();
        int lineNo=0;
        foreach(var line in File.ReadLines(path))
        {
            lineNo++;
            var t=line.AsSpan().TrimStart();
            if(t.Length<2 || !char.IsWhiteSpace(t[1]) || t[0] is not ('v' or 'f')) continue;
            char kind=t[0];
            int comment=t.IndexOf('#');
            if(comment>=0) t=t[..comment];
            t=t[1..];
            var first=Next(ref t);
            var second=Next(ref t);
            var third=Next(ref t);
            if(first.IsEmpty || second.IsEmpty || third.IsEmpty)
                throw new InvalidDataException($"Incomplete OBJ record at line {lineNo}.");
            if(kind=='v')
            {
                vertices.Add(Vertex(first,lineNo));
                vertices.Add(Vertex(second,lineNo));
                vertices.Add(Vertex(third,lineNo));
            }
            else
            {
                int count=vertices.Count/3;
                int root=Index(first,count,lineNo),prev=Index(second,count,lineNo);
                var token=third;
                while(!token.IsEmpty)
                {
                    int next=Index(token,count,lineNo);
                    faces.Add(root); faces.Add(prev); faces.Add(next);
                    prev=next;
                    token=Next(ref t);
                }
            }
        }
        if(faces.Count==0) throw new InvalidDataException("No OBJ faces found.");
        return new(Path.GetFileName(path),vertices.ToArray(),faces.ToArray());
    }

    static ReadOnlySpan<char> Next(ref ReadOnlySpan<char> remaining)
    {
        remaining=remaining.TrimStart();
        int i=0;
        while(i<remaining.Length && !char.IsWhiteSpace(remaining[i])) i++;
        var token=remaining[..i];
        remaining=remaining[i..];
        return token;
    }

    static float Vertex(ReadOnlySpan<char> token,int line)
    {
        float value=float.Parse(token,CultureInfo.InvariantCulture);
        if(!float.IsFinite(value) || Math.Abs(value)>100000)
            throw new InvalidDataException($"Bad vertex at {line}.");
        return value;
    }

    static int Index(ReadOnlySpan<char> token,int count,int line)
    {
        int slash=token.IndexOf('/');
        if(slash>=0) token=token[..slash];
        int i=int.Parse(token,CultureInfo.InvariantCulture);
        i=i<0?count+i:i-1;
        if((uint)i>=count) throw new InvalidDataException($"Bad face at {line}.");
        return i;
    }
}
