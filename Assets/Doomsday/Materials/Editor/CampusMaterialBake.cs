using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Only runs on explicit request before capture. The player never generates maps or measures meshes.
public static class CampusMaterialBake
{
    public const string Root = "Assets/Doomsday/Materials/";
    const string Library = Root + "Resources/CampusB/";
    const string Maps = Root + "Textures/";
    const int Side = 1024;

    static Texture2D Save(string id, int width, int height, Color32[] pixels)
    {
        string path = Maps + id + ".png";
        var t = new Texture2D(width, height, TextureFormat.RGBA32, false);
        t.SetPixels32(pixels);
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.sRGBTexture = true;
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.filterMode = FilterMode.Trilinear;
        imp.anisoLevel = 8;
        imp.mipmapEnabled = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static byte Byte(float x) => (byte)Mathf.Clamp(Mathf.RoundToInt(x),0,255);

    static Texture2D Balance(Texture src)
    {
        string original = AssetDatabase.GetAssetPath(src);
        string backup = Root+"Source-Backup/"+Path.GetFileName(original);
        if (!File.Exists(backup)) File.Copy(original,backup);
        byte[] bytes = File.ReadAllBytes(backup);
        if (!bytes.SequenceEqual(File.ReadAllBytes(original))) throw new IOException("Backup mismatch: "+original);
        var t = new Texture2D(2,2,TextureFormat.RGBA32,false);
        if (!t.LoadImage(bytes)) throw new IOException(original);
        var px = t.GetPixels32();
        double r=0,g=0,b=0;
        foreach(var p in px) { r+=p.r; g+=p.g; b+=p.b; }
        double avg=(r+g+b)/3;
        for(int i=0;i<px.Length;i++)
        {
            var p=px[i];
            float x=(float)(p.r*avg/r), y=(float)(p.g*avg/g), z=(float)(p.b*avg/b);
            float grey=.2126f*x+.7152f*y+.0722f*z;
            px[i]=new Color32(Byte(Mathf.Lerp(grey,x,.05f)),Byte(Mathf.Lerp(grey,y,.05f)),
                              Byte(Mathf.Lerp(grey,z,.05f)),p.a);
        }
        var map=Save("Neutral-"+src.name,t.width,t.height,px);
        Object.DestroyImmediate(t);
        return map;
    }

    static float Hash(int x,int y,int seed)
    {
        unchecked
        {
            uint n = (uint)(x*1973+y*9277+seed*26699);
            n ^= n>>16; n *= 0x7feb352du; n ^= n>>15; n *= 0x846ca68bu; n ^= n>>16;
            return (n & 65535)/32767.5f-1;
        }
    }

    // Periodic lattice noise. Neighbours wrap at each octave, including at the tile boundary.
    static float Noise(float u,float v,int period)
    {
        float x=u*period, y=v*period;
        int a=(int)x, b=(int)y, c=(a+1)%period, d=(b+1)%period;
        float fx=Mathf.SmoothStep(0,1,x-a), fy=Mathf.SmoothStep(0,1,y-b);
        return Mathf.Lerp(Mathf.Lerp(Hash(a,b,period),Hash(c,b,period),fx),
            Mathf.Lerp(Hash(a,d,period),Hash(c,d,period),fx),fy);
    }

    static Texture2D Panels(bool paving)
    {
        // 8 m repeat. Pavers 1 x .5 m with running bond. Concrete panels 2 x 2 m.
        int w=paving?128:256, h=paving?64:256;
        var pixels=new Color32[Side*Side];
        for(int y=0;y<Side;y++)
        for(int x=0;x<Side;x++)
        {
            float u=(x+.5f)/Side, v=(y+.5f)/Side;
            int row=y/h, xx=(x+(paving && row%2==1?w/2:0))%Side;
            float dx=xx%w+.5f, dy=y%h+.5f;
            float edge=Mathf.Min(Mathf.Min(dx,w-dx),Mathf.Min(dy,h-dy));
            float tone=Hash(xx/w,row,41), grain=Hash(x,y,22);
            float joint=1-Mathf.SmoothStep(0,1,Mathf.Clamp01(edge/(paving?1.95f:1.6f)));
            float l=(paving?162:176)+tone*(paving?8:5)+Noise(u,v,5)*4+Noise(u,v,17)*3+
                Noise(u,v,54)*3+Noise(u,v,210)*4+grain*(paving?6:5);
            l-=joint*(paving?49:38);
            if (edge>1 && edge<2 && (dy<2 || dx<2)) l+=5;
            if (grain<-.975f) l-=12;
            pixels[y*Side+x]=new Color32(Byte(l+1+tone),Byte(l),Byte(l-2-tone),255);
        }
        return Save(paving?"Paving":"Concrete",Side,Side,pixels);
    }

    static void Write(Material mat,string id)
    {
        string path=Library+id+".mat";
        mat.name=id;
        mat.hideFlags=HideFlags.None;
        var old=AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!old) AssetDatabase.CreateAsset(mat,path);
        else
        {
            EditorUtility.CopySerialized(mat,old);
            EditorUtility.SetDirty(old);
            Object.DestroyImmediate(mat);
        }
    }

    public static void Generate()
    {
        if (!Application.isBatchMode || EditorApplication.isPlaying) throw new InvalidOperationException();
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        EditorSceneManager.OpenScene(CampusMaterials.Campus);
        foreach(string path in new[]{Library,Maps,Root+"Source-Backup"}) Directory.CreateDirectory(path);
        AssetDatabase.Refresh();
        var log=new StringBuilder();
        var edits=new List<(MeshRenderer r, Material original, Material copy)>();
        var walls=new Dictionary<string,Texture2D>();
        try
        {
            TextureScaleReview.Apply(log,edits);
            foreach(var e in edits)
            {
                var m=new Material(e.copy);
                if(e.original.name=="___" || e.original.name=="___2")
                {
                    if(!walls.TryGetValue(e.original.name,out var balanced))
                        walls.Add(e.original.name,balanced=Balance(m.mainTexture));
                    m.mainTexture=balanced;
                    // The importer also baked the source mean into _Color. Neutralize both multipliers.
                    float grey=(m.color.r+m.color.g+m.color.b)/3;
                    m.color=new Color(grey,grey,grey,m.color.a);
                }
                Write(m,"R-"+e.r.name);
            }
        }
        finally
        {
            foreach(var e in edits) { e.r.sharedMaterial=e.original; Object.DestroyImmediate(e.copy); }
        }
        var shader=AssetDatabase.LoadAssetAtPath<Shader>(Root+"MetricSlabs.shader");
        if(!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader)) throw new InvalidDataException("MetricSlabs");
        foreach(var slot in new[]{"Color_A07","_Color_001_1"})
        {
            var m=new Material(shader){ mainTexture=Panels(slot=="Color_A07") };
            m.SetFloat("_Metres",8);
            Write(m,"Slot-"+slot);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        string dir="Reconstruction/Shots/B-Materials";
        Directory.CreateDirectory(dir);
        File.WriteAllText(dir+"/tiling.txt",log.ToString());
        Debug.Log("B baked 101 renderer materials, two slot materials and "+walls.Count+" wall maps");
    }
}
