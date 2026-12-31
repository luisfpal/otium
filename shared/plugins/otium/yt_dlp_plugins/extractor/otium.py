# Only to watch, not to save. YouTube takes over a second to write its list of qualities, and the player asks for it anyway,
# so here only its address is kept. Without this file the engine still works, only slower.
from yt_dlp.extractor.youtube import YoutubeIE


class _Otium(YoutubeIE, plugin_name='otium'):
    def _extract_m3u8_formats_and_subtitles(self, m3u8_url, *args, **kwargs):
        if kwargs.get('live'):
            return super()._extract_m3u8_formats_and_subtitles(m3u8_url, *args, **kwargs)
        return [{'format_id': 'all', 'url': m3u8_url, 'manifest_url': m3u8_url, 'protocol': 'm3u8_native', 'ext': 'mp4'}], {}
