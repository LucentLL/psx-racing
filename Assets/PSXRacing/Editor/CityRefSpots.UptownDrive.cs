using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using PSXRacing.City;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        static string Option(string key) => Environment.GetEnvironmentVariable("UPTOWN_"+key);
        public static void RunUptownDrive1224()
        {
            string hdWas=Environment.GetEnvironmentVariable("PSX_HD");
            float origCLT = Shader.GetGlobalFloat("_CLTMode");
            float origMode = Shader.GetGlobalFloat("_UptownOn"), origWear = Shader.GetGlobalFloat("_UptownWear");
            try { CaptureUptown(); }
            finally
            {
                Environment.SetEnvironmentVariable("PSX_HD",hdWas);
                Shader.SetGlobalFloat("_CLTMode",origCLT);
                Shader.SetGlobalFloat("_UptownOn",origMode);
                Shader.SetGlobalFloat("_UptownWear",origWear);
            }
        }

        static void CaptureUptown()
        {
            // Queue the two facade permutations while
            // building the arrays. The normal render request still waits for completion.
            var litShader = Shader.Find("PSX/Lit");
            if(litShader != null)
            {
                foreach (var keywords in new[]{"PSX_FACADE PSX_HD","PSX_FACADE"})
                {
                    var material = new Material(litShader){hideFlags = HideFlags.HideAndDontSave};
                    if(keywords.Length>0) foreach(string k in keywords.Split(' '))material.EnableKeyword(k);
                    ShaderUtil.CompilePass(material,0,false);
                    Object.DestroyImmediate(material);
                }
            }
            if (Option("BUILD")=="1") UptownArrayTool.Build();
            bool hd = Environment.GetEnvironmentVariable("PSX_HD")=="1";
            bool movie = Option("VIDEO")=="1";
            int frames = int.TryParse(Option("COUNT"),out int ct) ? ct : 300;
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName,"Screenshots",Option("OUT")??"uptown");
            Directory.CreateDirectory(dir);
            var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
            if(def.id!="Charlotte" || !PSXScreenshotTool.Open(def,out var cam,out var player)) throw new Exception("Charlotte");
            var output = Object.FindAnyObjectByType<PSXCameraOutput>();
            const int W = 1280, H = 720;
            if(output!=null)output.height=H;
            // No writes to player prefs for the comparison.
            if(!TexturePrefs.Enhanced) throw new Exception("Set the test profile to Enhanced");
            var world=Object.FindAnyObjectByType<CityWorld>();
            var map=CityMap.Get();
            var car=player.GetComponent<CarController>();
            var sun=NightLookShots.FindSun();
            if(!world||map==null||!car) throw new Exception("City or player missing");
            TextureHD.ResetMap();
            TextureHD.OffAll();
            PSXTexDecode.StampAll();
            UptownFacades.Sync();
            float tier = Shader.GetGlobalFloat("_UptownOn");
            if (tier != (hd?2:1)) throw new Exception($"Bad array binding {tier}");
            Debug.Log($"UPTOWN tier {tier}, car {car.name}, FOV {cam.fieldOfView}, gfx {SystemInfo.graphicsDeviceType}, HD sets {TextureHD.Applied}");
            var rt = new RenderTexture(W,H,32,RenderTextureFormat.ARGB32){filterMode=FilterMode.Point};
            rt.Create();
            var request = new RenderPipeline.StandardRequest {destination=rt};
            if(!RenderPipeline.SupportsRenderRequest(cam,request)) throw new Exception("URP");
            var pix = new Texture2D(W,H,TextureFormat.RGB24,false);
            var fs = new List<Vector4>();
            var center = new Vector3[10];
            var best = new float[10];
            var face = new Vector3[10];
            var count = new int[10];
            var codes = new int[10];
            var used = new HashSet<int>();
            var loc = new Vector2[10];
            for(int j=0;j<map.footprints.Length;j++)
            {
                var f=map.footprints[j];
                if(f.part) continue;
                int k=UptownFacades.Profile(f);
                if(k>0)
                {
                    loc[k]=f.centre;
                    Debug.Log($"UPTOWN MAP T{k} idx {j} at {f.centre} height {f.h} prop {f.propKind} hidden {f.hidden}");
                }
            }
            var hosts=new HashSet<int>();
            int trim=0,neighbors=0,lobby=0;
            var columns=new int[16];
            void Audit()
            {
                foreach(var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
                {
                    var mesh=mf.sharedMesh;
                    if(!mesh || !mesh.isReadable || !mesh.name.Contains("bld") || !mesh.HasVertexAttribute(VertexAttribute.TexCoord1) ||
                       mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord1)!=4 || !used.Add(mesh.GetHashCode()))continue;
                    mesh.GetUVs(1,fs);
                    var c=mesh.colors32;
                    var v=mesh.vertices;
                    var n=mesh.normals;
                    for(int j=0;j<fs.Count;j++)
                    {
                        var w=fs[j].w;
                        if(fs[j].z < -8000f) trim++;
                        else if(fs[j].z < -3900f) lobby++;
                        if(w<4096)continue;
                        int k=(int)(w/4096);
                        int col=(c[j].a>>5)+8*(c[j].r&1);
                        if(k>10||col==7||(c[j].a&16)!=0||w!=Mathf.Round(w)||w-k*4096>2305||
                           mesh.GetVertexAttributeFormat(VertexAttribute.TexCoord1)!=VertexAttributeFormat.Float32) throw new Exception("Unexpected tower vertex "+w);
                        if(k==10)
                        {
                            int host=(int)((fs[j].z+0.25f)/128f);
                            if(host<10 || host>=Shader.GetGlobalTexture("_CLTMassing").height) throw new Exception("Bad row "+host);
                            hosts.Add(host);
                            columns[col]++;
                            neighbors++;
                            continue;
                        }
                        count[k]++;
                        codes[k]|=1<<col;
                        var pt=mf.transform.TransformPoint(v[j]);
                        if(Vector2.Distance(new Vector2(pt.x,pt.z),loc[k])>135)throw new Exception($"T{k} outside footprint {pt} {loc[k]}");
                        if(j+3>=fs.Count || fs[j].x+fs[j].y<5 || fs[j+3].w!=w || v[j+1].y<=v[j].y ||
                           Mathf.Abs(fs[j].x-fs[j+1].x)>0.05f || Mathf.Abs(fs[j].x-fs[j+3].x)<1f)continue;
                        var a=mf.transform.TransformPoint(v[j+1]);
                        var b=mf.transform.TransformPoint(v[j+2]);
                        var d=mf.transform.TransformPoint(v[j+3]);
                        var right=mf.transform.TransformDirection(n[j]);
                        float area=Vector3.Cross(a-pt,b-pt).magnitude;
                        float midY = (pt.y + b.y)*0.5f;
                        // Prefer the unobstructed shaft over the podium and roof.
                        if(midY>165 && midY<204)area*=3;
                        if(area>best[k]&&Mathf.Abs(right.y)<0.1f)
                        {
                            best[k]=area;
                            center[k]=(pt+a+b+d)*0.25f;
                            face[k]=right.normalized;
                        }
                    }
                }
            }
            void At(string when)
            {
                int hour=HourOf(when);
                RaceHandoff.CalendarDay=0;
                TimeOfDay.Apply(hour,sun);
                var globals=Object.FindAnyObjectByType<PSXGlobals>();
                if(globals)globals.Apply();
                var t=TimeOfDay.At(hour);
                NightGlow.PreviewAll(t.lightsOn);
                foreach(var l in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude))l.PreviewBuild(t.lightsOn);
                PSXTexDecode.StampAll();
                Debug.Log($"UPTOWN {when} hour {hour} lights {t.lightsOn}, hd {TextureHD.Applied}");
            }
            // A scripted pose has no wheel speed. Hide the race overlay in both views.
            foreach(var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                if(canvas.renderMode!=RenderMode.WorldSpace && canvas.worldCamera==cam)canvas.enabled=false;
            cam.cullingMask &= ~LayerMask.GetMask("UI");
            cam.aspect=(float)W/H;
            cam.fieldOfView=59;
            void View(string id,Vector3 eye,Quaternion rot,int state)
            {
                Shader.SetGlobalFloat("_UptownOn",state<0?0:tier);
                Shader.SetGlobalFloat("_CLTMode",state<0?0:state);
                Shader.SetGlobalFloat("_UptownWear",1);
                cam.transform.SetPositionAndRotation(eye,rot);
                StreetLights.Push(eye,rot*Vector3.forward);
                if(id.StartsWith("drive0")||id.EndsWith("0000"))Debug.Log($"UPTOWN FIELD {id} {Shader.GetGlobalVector("_PSXLampFieldST")} CLT {Shader.GetGlobalFloat("_CLTMode")}");
                CarLights.PushGlobals();
                RenderPipeline.SubmitRenderRequest(cam,request);
                var prev=RenderTexture.active;
                var shown=PSXScreenshotTool.Dithered(rt);
                RenderTexture.active=shown;
                pix.ReadPixels(new Rect(0,0,W,H),0,0,false);
                pix.Apply(false);
                RenderTexture.active=prev;
                if(shown!=rt){shown.Release();Object.DestroyImmediate(shown);}
                File.WriteAllBytes(Path.Combine(dir,id+(movie?".jpg":".png")),movie?pix.EncodeToJPG(96):pix.EncodeToPNG());
            }
            // Route reconstructed from the Charlotte road graph, advancing the real vehicle in lane.
            Vector3 Lane(Vector2 q)
            {
                if(!Snap(map,q,"Tryon",out var e,out float s,out bool named)||!named)throw new Exception("Tryon snap");
                var p=e.PointAt(s);
                var tangent=e.TangentAt(s).normalized;
                bool forward=tangent.x>=0;
                if(!forward)tangent=-tangent;
                LineModel.ExtentsAlongOsm(e,s,out var minus,out var plus);
                // The outer northbound lane centre follows the varying right edge.
                float curb=forward?minus-e.shr:plus-e.shl;
                float offset=Mathf.Clamp(curb-1.8f,0.0f,5.3f);
                return new Vector3(p.x,e.YAt(s)+0.35f,p.y)+new Vector3(tangent.y,0,-tangent.x)*offset;
            }
            var start=LL(35.22235,-80.85016);
            var finish=LL(35.22862,-80.84100);
            var path=new Vector3[101];
            for(int i=0;i<=100;i++) path[i]=Lane(Vector2.Lerp(start,finish,i/100f));
            Vector3 Pos(float f) {
                float z=Mathf.Clamp01(f)*100;
                int i=Mathf.Min(99,(int)z);
                return Vector3.Lerp(path[i],path[i+1],z-i);
            }
            Vector3 Smooth(float f) => (Pos(f-0.020f)+4*Pos(f-0.010f)+6*Pos(f)+4*Pos(f+0.010f)+Pos(f+0.020f))/16f;
            Debug.Log($"UPTOWN drive {path[0]} to {path[100]}");
            File.WriteAllLines(Path.Combine(dir,"route.csv"),Array.ConvertAll(path,p=>p.ToString("F3")));
            world.EnsureRing(path[29],2);
            world.EnsureRing(path[76],2);
            if(!movie)
            {
                world.EnsureRing(path[0],1);
                world.EnsureRing(path[100],1);
                Audit();
                Debug.Log($"UPTOWN DISTRICT {hosts.Count} hosts {neighbors} vertices trim {trim} lobby {lobby} columns {string.Join(",",columns)}");
                if(hosts.Count<30||trim==0) throw new Exception("Missing district");
                for(int k=1;k<=9;k++)Debug.Log($"UPTOWN MESH T{k} {count[k]} vertices colbits {codes[k]} area {best[k]} at {center[k]} normal {face[k]}");
                for(int k=1;k<=9;k++)if(count[k]==0||best[k]<1)throw new Exception("Missing facade T"+k);
                PSXTexDecode.StampAll();
                int live=0;
                foreach(var m in Resources.FindObjectsOfTypeAll<Material>())
                    if(m && m.IsKeywordEnabled("PSX_FACADE")) {
                        if(m.IsKeywordEnabled(TextureHD.Keyword))live++;
                        Debug.Log($"UPTOWN MAT {m.name} HD {m.IsKeywordEnabled(TextureHD.Keyword)}");
                    }
                if(hd&&live==0)throw new Exception("No HD facade keyword");
            }
            string rootDir = dir;
            void RenderPass()
            {
            foreach(string when in new[]{"noon","night"})
            {
                At(when);
                int steps=movie?frames:9;
                for(int i=0;i<steps;i++)
                {
                    float progress=(float)i/(steps-1);
                    float f=Mathf.Lerp(0.015f,0.985f,progress);
                    Vector3 at=Smooth(f);
                    var ahead=(Smooth(f+0.013f)-Smooth(f-0.013f)).normalized;
                    var yaw=Quaternion.LookRotation(Vector3.ProjectOnPlane(ahead,Vector3.up));
                    car.TeleportTo(at,yaw);
                    var eye=at+ahead*3.1f+Vector3.up*0.98f;
                    var rot=Quaternion.LookRotation(ahead+Vector3.up*0.064f);
                    if(movie)View($"{when}_{i:0000}",eye,rot,2);
                    else
                    {
                        for(int mode=0;mode<=2;mode++)View($"drive{i}_{when}_{mode}",eye,rot,mode);
                        if(i==1 || i==3 || i==5 || i==7)
                        {
                            for(int side=0; side<=1; side++)
                            {
                                var look=Quaternion.AngleAxis(side==0?-54f:54f,Vector3.up)*ahead+Vector3.up*0.21f;
                                for(int mode=0;mode<=2;mode++) View($"block{i/2*2+side}_{when}_{mode}",eye,Quaternion.LookRotation(look),mode);
                            }
                        }
                    }
                    if(i%40==0)Debug.Log($"UPTOWN {when} frame {i} at {at}");
                }
                if(!movie)
                {
                    for(int k=1;k<=9;k++)
                    {

                        var dirF=face[k];
                        Vector3 eye=center[k]+dirF*22f+Vector3.Cross(Vector3.up,dirF)*10f-Vector3.up*6;
                        for(int mode=0;mode<=2;mode++)
                            View($"T{k}_{when}_{mode}",eye,Quaternion.LookRotation(center[k]-eye),mode);
                    }
                }
            }
            }
            RenderPass();
            if (hd && !movie && Option("BOTH") == "1")
            {
                // Switch texture tier on the same set of meshes. No preference file changes.
                Environment.SetEnvironmentVariable("PSX_HD","0");
                TextureHD.OffAll();
                PSXTexDecode.StampAll();
                UptownFacades.Sync();
                tier=Shader.GetGlobalFloat("_UptownOn");
                if (tier!=1) throw new Exception("Enhanced not bound");
                dir = rootDir+"_enh";
                Directory.CreateDirectory(dir);
                RenderPass();
                Environment.SetEnvironmentVariable("PSX_HD","1");
                PSXTexDecode.StampAll();
                UptownFacades.Sync();
                tier=Shader.GetGlobalFloat("_UptownOn");
                if (tier!=2 || TextureHD.Applied==0)throw new Exception("Failed to return to HD");
                if(frames>0)
                {
                    dir=rootDir+"_motion";
                    Directory.CreateDirectory(dir);
                    movie=true;
                    RenderPass();
                }
                movie=false;
                if(Option("SMOKE")=="1")
                {
                    // Editor-only smoke check. Change only the in-memory cache, never PlayerPrefs.
                    var pref=typeof(TexturePrefs).GetField("cached",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
                    int cached=(int)pref.GetValue(null);
                    dir=rootDir+"_smoke";
                    Directory.CreateDirectory(dir);
                    try
                    {
                        foreach(bool classic in new[]{false,true})
                        {
                            if(classic)
                            {
                                pref.SetValue(null,0);
                                TextureTier.ApplyAll();
                                TextureHD.OffAll();
                                PSXTexDecode.StampAll();
                                UptownFacades.Sync();
                                if(Shader.GetGlobalFloat("_UptownOn")!=0 || Shader.GetGlobalFloat("_CLTMode")!=0)
                                    throw new Exception("Classic binding");
                            }
                            foreach(string when in new[]{"noon","night"})
                            {
                                At(when);
                                float f=0.015f+0.97f/8;
                                var at=Smooth(f);
                                var ahead=(Smooth(f+0.013f)-Smooth(f-0.013f)).normalized;
                                car.TeleportTo(at,Quaternion.LookRotation(Vector3.ProjectOnPlane(ahead,Vector3.up)));
                                View((classic?"classic_":"off_")+when,at+ahead*3.1f+Vector3.up*0.98f,Quaternion.LookRotation(ahead+Vector3.up*0.064f),-1);
                            }
                            Debug.Log($"UPTOWN SMOKE Classic {classic} Enhanced {TexturePrefs.Enhanced} bind {Shader.GetGlobalFloat("_UptownOn")}");
                        }
                    }
                    finally
                    {
                        pref.SetValue(null,cached);
                        TextureTier.ApplyAll();
                        PSXTexDecode.StampAll();
                        UptownFacades.Sync();
                    }
                    if(Shader.GetGlobalFloat("_UptownOn")!=2)throw new Exception("HD rebind");
                }
            }
            rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(pix);
            Debug.Log("UPTOWN DRIVE OK");
        }
    }
}
