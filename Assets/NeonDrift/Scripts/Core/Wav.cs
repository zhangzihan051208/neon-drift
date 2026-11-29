using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 读 16 bit PCM 的 WAV（音效 Sfx 和音乐 Music 共用）。
    /// Decode 是纯 C#、不碰 Unity 的东西，可以放到后台线程里跑；ToClip 必须在主线程。
    /// </summary>
    public static class Wav
    {
        public class Pcm { public float[] data; public int channels, rate; }

        /// <summary>解码；不是 16 bit PCM WAV 就返回 null。</summary>
        public static Pcm Decode(byte[] b)
        {
            if (b == null || b.Length < 44 || b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F') return null;
            int ch = 1, sr = 44100, bits = 16, pos = 12, dataPos = -1, dataLen = 0;
            while (pos + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
                int len = System.BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ") { ch = System.BitConverter.ToInt16(b, pos + 10); sr = System.BitConverter.ToInt32(b, pos + 12); bits = System.BitConverter.ToInt16(b, pos + 22); }
                else if (id == "data") { dataPos = pos + 8; dataLen = System.Math.Min(len, b.Length - dataPos); break; }
                pos += 8 + len + (len & 1);
            }
            if (dataPos < 0 || bits != 16 || ch < 1) return null;
            int count = dataLen / 2 / ch * ch;
            var data = new float[count];
            for (int i = 0, j = dataPos; i < count; i++, j += 2) data[i] = (short)(b[j] | (b[j + 1] << 8)) / 32768f;
            return new Pcm { data = data, channels = ch, rate = sr };
        }

        /// <summary>做成 AudioClip（主线程）。</summary>
        public static AudioClip ToClip(Pcm p, string name)
        {
            var clip = AudioClip.Create(name, p.data.Length / p.channels, p.channels, p.rate, false);
            clip.SetData(p.data, 0);
            return clip;
        }

        /// <summary>解码 + 做成 AudioClip；读不了返回 null。</summary>
        public static AudioClip Load(byte[] b, string name)
        {
            var p = Decode(b);
            return p == null ? null : ToClip(p, name);
        }
    }
}
