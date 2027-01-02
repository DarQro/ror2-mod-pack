using UnityEngine;

namespace Ashmane
{
    internal static class Voice
    {
        internal static AudioClip snarl, chime, quake, wind, roar;
        internal static void Init()
        {
            AudioClip Clip(string name)
            {
                var bytes = Assets.Bytes(name+".pcm");
                var samples = new float[bytes.Length/2];
                for (int i=0; i<samples.Length; i++) samples[i] = System.BitConverter.ToInt16(bytes,i*2)/32768f;
                var clip = AudioClip.Create("Ashmane " + name,samples.Length,1,24000,false);
                clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
                clip.SetData(samples,0);
                return clip;
            }
            snarl=Clip("snarl"); chime=Clip("chime"); quake=Clip("quake"); wind=Clip("wind"); roar=Clip("roar");
        }
    }

    public partial class FormController
    {
        AudioSource voice;
        internal void Sound(AudioClip clip, float volume=.32f)
        {
            if (!clip || Application.isBatchMode || !body.hasEffectiveAuthority) return;
            if (!voice)
            {
                voice=gameObject.AddComponent<AudioSource>();
                voice.playOnAwake=false;
                voice.spatialBlend=0;
            }
            voice.PlayOneShot(clip,volume * Settings.volume.Value);
        }
    }
}
