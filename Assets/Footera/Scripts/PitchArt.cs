using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Footera
{
    // Bake the field and its markings into one mesh. Kits share meshes and one material.
    internal sealed class PitchArt
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<int> indices = new List<int>();
        readonly List<Mesh> owned = new List<Mesh>();
        readonly Material material;
        readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        public readonly Mesh[] Kits = new Mesh[5];
        public readonly Mesh Ball, Marker, Shadow, Yellow, Red;
        readonly GoalNet[] nets = new GoalNet[2];

        public PitchArt(Material material, Transform parent)
        {
            this.material = material;
            var white = (Color)new Color32(235, 240, 220, 255);
            Box(0,-.27f,0, 128,.3f,84, new Color32(44,97,80,255));
            for (int i = 0; i < 14; i++)
                Box(-48.75f + 7.5f*i,-.08f,0,7.5f,.14f,68,
                    i % 2 == 0 ? new Color32(59,143,91,255) : new Color32(65,152,96,255));
            Stripe(0,0,.15f,68,white);
            foreach (int s in new[] {-1,1})
            {
                Stripe(0,s*34,105,.14f,white);
                Stripe(s*52.5f,0,.14f,68,white);
                Area(s,16.5f,20.16f,white);
                Area(s,5.5f,9.16f,white);
                Stripe(s*41.5f,0,.32f,.32f,white);
                for (int j = -1; j <= 1; j += 2)
                {
                    Box(s*52.5f,.76f,j*34,.05f,1.52f,.05f,white);
                    Box(s*52.71f,1.38f,j*34,.42f,.28f,.025f,new Color32(255,190,45,255));
                    Box(s*52.5f,1.22f,j*3.66f,.14f,2.44f,.14f,white);
                    Box(s*53.5f,2.44f,j*3.66f,2,.1f,.11f,white);
                    Box(s*54.5f,1.22f,j*3.66f,.09f,2.44f,.09f,white);
                }
                Box(s*52.5f,2.44f,0,.14f,.14f,7.45f,white);
                nets[s > 0 ? 0 : 1] = new GoalNet(s, parent, material, linear);
                for(int j=0;j<3;j++)
                    Box(0,.55f+j*.65f,s*(38+j*1.6f),118,1+j*.8f,1.6f,
                        j%2==0 ? new Color32(39,65,75,255) : new Color32(88,110,113,255));
            }
            Ring(9.15f,.16f,.017f,64,white);
            Stripe(0,0,.35f,.35f,white);
            Spawn("Campo", Finish("Campo"), parent);
            Color32[] shirts = {new Color32(37,112,218,255),new Color32(231,76,58,255),
                new Color32(244,186,43,255),new Color32(127,77,176,255),new Color32(28,33,37,255)};
            var dark = new Color32(34,47,66,255);
            for(int i=0;i<Kits.Length;i++)
            {
                var skin = i%2==0 ? new Color32(177,122,86,255) : new Color32(201,149,112,255);
                var weights=new List<BoneWeight>();
                void Part(Joint joint,float x,float y,float z,float w,float h,float d,Color color)
                {
                    Box(x,y,z,w,h,d,color);
                    var weight=new BoneWeight {boneIndex0=(int)joint,weight0=1};
                    while(weights.Count<vertices.Count) weights.Add(weight);
                }
                Part(Joint.Hips,0,.90f,0,.55f,.23f,.35f,dark);
                Part(Joint.Chest,0,1.27f,0,.65f,.51f,.39f,shirts[i]);
                Part(Joint.Chest,0,1.38f,.202f,.64f,.075f,.02f,white);
                Part(Joint.Head,0,1.69f,0,.36f,.35f,.34f,skin);
                Part(Joint.Head,0,1.85f,-.02f,.37f,.10f,.35f,dark);
                for(int side=0;side<2;side++)
                {
                    float sign=side==0?-1:1;
                    int arm=(int)Joint.LeftArm+3*side, leg=(int)Joint.LeftThigh+3*side;
                    Part((Joint)arm,sign*.39f,1.34f,0,.18f,.26f,.24f,shirts[i]);
                    Part((Joint)(arm+1),sign*.405f,1.06f,0,.145f,.27f,.16f,skin);
                    Part((Joint)(arm+2),sign*.41f,.89f,.03f,.15f,.13f,.17f,i==2 || i==3?white:(Color)skin);
                    Part((Joint)leg,sign*.16f,.74f,.015f,.22f,.36f,.25f,dark);
                    Part((Joint)leg,sign*.16f,.55f,.025f,.18f,.12f,.20f,skin);
                    Part((Joint)(leg+1),sign*.16f,.31f,.02f,.18f,.40f,.20f,white);
                    Part((Joint)(leg+2),sign*.16f,.10f,.06f,.21f,.16f,.32f,dark);
                }
                Kits[i]=Finish("Uniforme "+i,weights);
            }
            const int slices=10, bands=6;
            for(int r=0;r<bands;r++) for(int j=0;j<slices;j++)
                Quad(Globe(r,j),Globe(r+1,j),Globe(r+1,j+1),Globe(r,j+1),
                    (r+j*2)%5==1 ? (Color)dark : white);
            Ball=Finish("Bola");
            Ring(.78f,.13f,.025f,32,new Color32(255,220,52,255));
            Marker=Finish("Seleção");
            Ring(.50f,.49f,.013f,12,new Color32(39,98,65,255));
            Shadow=Finish("Sombra");
            Box(0,.13f,0,.20f,.29f,.025f,Color.yellow);
            Yellow=Finish("Amarelo");
            Box(0,.13f,0,.20f,.29f,.025f,Color.red);
            Red=Finish("Vermelho");
        }

        static Vector3 Globe(int r,int j)
        {
            float lat = -Mathf.PI*.5f + r*Mathf.PI/6, lon = j*Mathf.PI/5;
            return new Vector3(Mathf.Cos(lat)*Mathf.Cos(lon),Mathf.Sin(lat),
                Mathf.Cos(lat)*Mathf.Sin(lon))*MatchModel.BallRadius;
        }

        void Area(int sign,float depth,float width,Color c)
        {
            Stripe(sign*(52.5f-depth),0,.14f,width*2,c);
            Stripe(sign*(52.5f-depth*.5f),width,depth,.14f,c);
            Stripe(sign*(52.5f-depth*.5f),-width,depth,.14f,c);
        }

        void Stripe(float x,float z,float w,float d,Color c)
        {
            float h=.014f;
            Quad(new Vector3(x-w/2,h,z-d/2),new Vector3(x-w/2,h,z+d/2),
                new Vector3(x+w/2,h,z+d/2),new Vector3(x+w/2,h,z-d/2),c);
        }

        void Ring(float radius,float width,float height,int segments,Color c)
        {
            for(int i=0;i<segments;i++)
            {
                float a=2*Mathf.PI*i/segments, b=2*Mathf.PI*(i+1)/segments;
                var u=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var v=new Vector3(Mathf.Cos(b),0,Mathf.Sin(b));
                var y=Vector3.up*height;
                Quad(y+u*radius,y+u*(radius-width),y+v*(radius-width),y+v*radius,c);
            }
        }

        void Box(float x,float y,float z,float w,float h,float d,Color c)
        {
            var origin=new Vector3(x,y,z);
            var right=Vector3.right*(w/2); var up=Vector3.up*(h/2); var front=Vector3.forward*(d/2);
            Face(origin+up,right,front,c); Face(origin-up,right,-front,c);
            Face(origin+front,up,right,c); Face(origin-front,up,-right,c);
            Face(origin+right,front,up,c); Face(origin-right,front,-up,c);
        }

        void Face(Vector3 center,Vector3 u,Vector3 v,Color c)
        {
            Quad(center-u-v,center-u+v,center+u+v,center+u-v,c);
        }

        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color)
        {
            int i=vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            Color32 shade=linear ? color.linear : color;
            for(int k=0;k<4;k++) colors.Add(shade);
            indices.Add(i); indices.Add(i+1); indices.Add(i+2);
            indices.Add(i); indices.Add(i+2); indices.Add(i+3);
        }

        Mesh Finish(string name,List<BoneWeight> weights=null)
        {
            var mesh=new Mesh {name=name};
            mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetTriangles(indices,0);
            if(weights!=null)
            {
                var bind=new Matrix4x4[PlayerSkeleton.Count];
                for(int j=0;j<bind.Length;j++) bind[j]=Matrix4x4.Translate(-PlayerSkeleton.Bind[j]);
                mesh.bindposes=bind;
                mesh.boneWeights=weights.ToArray();
            }
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.UploadMeshData(true);
            vertices.Clear(); colors.Clear(); indices.Clear(); owned.Add(mesh);
            return mesh;
        }

        public Transform Spawn(string name,Mesh mesh,Transform parent)
        {
            var obj=new GameObject(name);
            obj.transform.SetParent(parent,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            return obj.transform;
        }

        public void UpdateNets(MatchModel match, float dt)
        {
            foreach(var net in nets) net.Update(match, dt);
        }

        public void Dispose()
        {
            foreach(var net in nets) net.Dispose();
            foreach(var mesh in owned) Object.Destroy(mesh);
        }

        // Four connected panels, fixed at the posts and ground, with a damped
        // travelling displacement wave. One dynamic mesh per goal; no cloth solver,
        // colliders, rigidbodies, or per-frame managed allocations.
        sealed class GoalNet
        {
            readonly int sign;
            readonly Mesh mesh;
            readonly Vector3[] rest, current;
            readonly int[] edgeA, edgeB;
            readonly float[] anchor;
            readonly Vector3[] renderVertices;
            readonly GameObject obj;
            uint sequence;
            float age = 10, strength;
            Vector3 point, normal;
            bool moving;

            public GoalNet(int sign, Transform parent, Material material, bool linear)
            {
                this.sign = sign;
                var nodes = new List<Vector3>();
                var weights = new List<float>();
                var a = new List<int>();
                var b = new List<int>();
                float front = sign * MatchModel.HalfLength, back = sign * (MatchModel.HalfLength + MatchModel.GoalDepth);
                float w = MatchModel.GoalHalf, h = MatchModel.GoalHeight;
                void Edge(int i, int j) { a.Add(i); b.Add(j); }
                void Panel(Vector3 origin, Vector3 u, Vector3 v, int cols, int rows, bool frontFixed)
                {
                    int start = nodes.Count;
                    for(int j=0;j<=rows;j++)
                    for(int i=0;i<=cols;i++)
                    {
                        float x=i/(float)cols, y=j/(float)rows;
                        nodes.Add(origin+u*x+v*y);
                        // Keep outside supports anchored, with soft edges near the frame.
                        float pin=Mathf.Sin(Mathf.PI*x)*Mathf.Sin(Mathf.PI*y);
                        weights.Add(Mathf.Pow(Mathf.Max(0,pin),.48f));
                        int index=start+j*(cols+1)+i;
                        if(i>0) Edge(index-1,index);
                        if(j>0) Edge(index-cols-1,index);
                    }
                }
                Panel(new Vector3(back,0,-w),new Vector3(0,0,2*w),new Vector3(0,h,0),24,8,false);
                Panel(new Vector3(front,0,-w),new Vector3(back-front,0,0),new Vector3(0,h,0),7,8,true);
                Panel(new Vector3(front,0,w),new Vector3(back-front,0,0),new Vector3(0,h,0),7,8,true);
                Panel(new Vector3(front,h,-w),new Vector3(back-front,0,0),new Vector3(0,0,2*w),7,24,true);
                rest=nodes.ToArray(); current=new Vector3[rest.Length]; anchor=weights.ToArray();
                edgeA=a.ToArray(); edgeB=b.ToArray();
                renderVertices=new Vector3[edgeA.Length*8];
                var colors=new Color32[renderVertices.Length];
                var triangles=new int[edgeA.Length*24];
                var tint=new Color(.91f,.94f,.90f);
                Color32 color=linear?tint.linear:tint;
                for(int i=0;i<colors.Length;i++) colors[i]=color;
                for(int i=0;i<edgeA.Length*2;i++)
                {
                    int v=i*4,t=i*12;
                    triangles[t]=v; triangles[t+1]=v+1; triangles[t+2]=v+2;
                    triangles[t+3]=v; triangles[t+4]=v+2; triangles[t+5]=v+3;
                    triangles[t+6]=v; triangles[t+7]=v+2; triangles[t+8]=v+1;
                    triangles[t+9]=v; triangles[t+10]=v+3; triangles[t+11]=v+2;
                }
                mesh=new Mesh {name="Rede elástica"};
                mesh.MarkDynamic();
                System.Array.Copy(rest,current,rest.Length);
                BuildVertices();
                mesh.vertices=renderVertices; mesh.colors32=colors; mesh.triangles=triangles;
                mesh.RecalculateNormals();
                mesh.bounds=new Bounds(new Vector3((front+back)*.5f,h*.5f,0),new Vector3(5,6,11));
                obj=new GameObject("Rede dinâmica "+sign);
                obj.transform.SetParent(parent,false);
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=material;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
            }

            void BuildVertices()
            {
                const float radius=.012f;
                for(int i=0;i<edgeA.Length;i++)
                {
                    var a=current[edgeA[i]]; var b=current[edgeB[i]];
                    var direction=(b-a).normalized;
                    var axis=Vector3.Cross(direction,Mathf.Abs(direction.y)>.85f?Vector3.right:Vector3.up).normalized*radius;
                    var cross=Vector3.Cross(direction,axis);
                    int j=i*8;
                    renderVertices[j]=a-axis; renderVertices[j+1]=a+axis;
                    renderVertices[j+2]=b+axis; renderVertices[j+3]=b-axis;
                    renderVertices[j+4]=a-cross; renderVertices[j+5]=a+cross;
                    renderVertices[j+6]=b+cross; renderVertices[j+7]=b-cross;
                }
            }

            public void Update(MatchModel match,float dt)
            {
                if(sequence!=match.NetImpactSequence)
                {
                    sequence=match.NetImpactSequence;
                    var p=match.NetImpactPoint;
                    if(p.X*sign>0)
                    {
                        point=new Vector3(p.X,p.Y,p.Z);
                        var n=match.NetImpactNormal;
                        normal=new Vector3(n.X,n.Y,n.Z);
                        strength=match.NetImpactStrength;
                        age=match.NetImpactAge;
                        moving=true;
                    }
                }
                if(!moving) return;
                age+=Mathf.Min(dt,.1f);
                if(age>=1.45f || match.State!=Phase.Celebrating)
                {
                    System.Array.Copy(rest,current,rest.Length);
                    moving=false;
                }
                else
                {
                    for(int i=0;i<rest.Length;i++)
                    {
                        float distance=Vector3.Distance(rest[i],point);
                        float t=age-distance*.055f;
                        float wave=t<=0?0:Mathf.Sin(t*20f)*Mathf.Exp(-t*5f);
                        float falloff=Mathf.Exp(-distance*distance/3.8f);
                        float displacement=wave*falloff*anchor[i]*(.14f+strength*1.05f);
                        current[i]=rest[i]+normal*displacement;
                    }
                }
                BuildVertices();
                mesh.vertices=renderVertices;
            }

            public void Dispose() { Object.Destroy(mesh); Object.Destroy(obj); }
        }
    }
}
