using Shared.GameFormats.Audio.Codecs.Vorbis;
using Shared.GameFormats.Audio.Containers.Ogg;
using Shared.GameFormats.Audio.Formats.Pcm;
using Shared.GameFormats.Wwise.Wem.V132.Decoding;
using Shared.GameFormats.Wwise.Wem.V132.Encoding;

namespace Shared.GameFormats.Wwise.Wem.V132
{
    /// <summary>Converts .wem files to the general audio types, which don't know about Wwise themselves</summary>
    public static class WemConverter
    {
        public static VorbisAudio ToVorbis(byte[] wemBytes)
        {
            var wemFile = WemFile.CreateFromWemBytes(wemBytes);
            var decoder = new WemVorbisDecoder(new WwiseCodebookLibrary());
            return decoder.Decode(wemFile);
        }

        public static OggFile ToOgg(byte[] wemBytes) => OggFile.CreateFromVorbisAudio(ToVorbis(wemBytes));

        public static PcmAudio ToPcm(byte[] wemBytes) => PcmAudio.CreateFromOggBytes(ToOgg(wemBytes).WriteData());
    }
}
