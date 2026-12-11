using UnityEngine;

namespace Footera
{
    public static class PlayerSkeleton
    {
        public const int Count=15;
        public static readonly int[] Parent={-1,0,1,0,3,4,0,6,7,1,9,10,1,12,13};
        // Absolute pivot positions in the mesh bind pose, in pitch metres.
        public static readonly Vector3[] Bind={
            new Vector3(0,.92f,0),new Vector3(0,1.04f,0),new Vector3(0,1.54f,0),
            new Vector3(-.16f,.92f,0),new Vector3(-.16f,.50f,.035f),new Vector3(-.16f,.10f,0),
            new Vector3(.16f,.92f,0),new Vector3(.16f,.50f,.035f),new Vector3(.16f,.10f,0),
            new Vector3(-.36f,1.45f,0),new Vector3(-.405f,1.18f,0),new Vector3(-.41f,.92f,.03f),
            new Vector3(.36f,1.45f,0),new Vector3(.405f,1.18f,0),new Vector3(.41f,.92f,.03f)};
        public static string Path(int i) => Parent[i]<0 ? ((Joint)i).ToString() : Path(Parent[i])+"/"+(Joint)i;
        public static Transform[] Create(Transform root)
        {
            var bones=new Transform[Count];
            for(int i=0;i<Count;i++)
            {
                var t=new GameObject(((Joint)i).ToString()).transform;
                t.SetParent(Parent[i]<0?root:bones[Parent[i]],false);
                t.localPosition=Bind[i]-(Parent[i]<0?Vector3.zero:Bind[Parent[i]]);
                bones[i]=t;
            }
            return bones;
        }
    }
}
