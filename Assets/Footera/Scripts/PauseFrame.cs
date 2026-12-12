using UnityEngine;

namespace Footera
{
    // Render the frozen scene once through the normal URP camera. No full-size
    // screenshots, CPU readback or blur pass on live gameplay frames.
    internal sealed class PauseFrame
    {
        RenderTexture capture,blurred,previous;
        Camera source;
        float oldScale;
        bool oldAudio;
        int frame;
        internal Texture Image => blurred?blurred:capture;

        static RenderTexture Target(int width,int height,int depth)
        {
            var texture=RenderTexture.GetTemporary(width,height,depth,RenderTextureFormat.ARGB32);
            texture.filterMode=FilterMode.Bilinear;
            texture.wrapMode=TextureWrapMode.Clamp;
            return texture;
        }

        internal void Freeze(Camera camera,bool mute=true)
        {
            if(source) return;
            oldAudio=AudioListener.pause;
            oldScale=Time.timeScale;
            if(mute) AudioListener.pause=true;
            Time.timeScale=0;
            source=camera;
            previous=camera.targetTexture;
            frame=Time.frameCount;
            int width=Mathf.Clamp(Mathf.RoundToInt(camera.aspect*288),320,832);
            capture=Target(width,288,24);
            source.targetTexture=capture;
        }

        internal void FinishCapture()
        {
            if(!capture || Time.frameCount==frame) return;
            var active=RenderTexture.active;
            var half=Target(capture.width/2,capture.height/2,0);
            blurred=Target(capture.width/4,capture.height/4,0);
            Graphics.Blit(capture,half);
            Graphics.Blit(half,blurred);
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(half);
            source.enabled=false;
            source.targetTexture=previous;
            RenderTexture.ReleaseTemporary(capture);
            capture=null;
        }

        internal void Restore()
        {
            if(!capture && !blurred) return;
            if(source)
            {
                source.targetTexture=previous;
                source.enabled=true;
            }
            if(capture) RenderTexture.ReleaseTemporary(capture);
            if(blurred) RenderTexture.ReleaseTemporary(blurred);
            capture=blurred=previous=null;
            source=null;
            Time.timeScale=oldScale;
            AudioListener.pause=oldAudio;
        }
    }
}
