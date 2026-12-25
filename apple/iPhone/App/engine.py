"""yt-dlp inside the app. iPhone runs no second program, so what the Mac asks of a command line is asked of functions here."""
import json
import os
import sys
import threading

import otium

_stopped = set()
_lock = threading.Lock()


class Stopped(Exception):
    pass


def load(job, zip_path):
    """Puts one version of yt-dlp in place, instead of the one before."""
    for name in [n for n in sys.modules if n.split('.')[0] == 'yt_dlp']:
        del sys.modules[name]
    sys.path[:] = [p for p in sys.path if 'yt-dlp' not in p]
    sys.path.insert(0, zip_path)
    from yt_dlp.extractor.youtube.jsc._builtin.ejs import EJSBaseJCP
    from yt_dlp.extractor.youtube.jsc.provider import register_preference, register_provider
    from yt_dlp.extractor.youtube.pot._provider import BuiltinIEContentProvider
    from yt_dlp.version import __version__

    @register_provider
    class AppleJCP(EJSBaseJCP, BuiltinIEContentProvider):
        PROVIDER_NAME = JS_RUNTIME_NAME = 'apple'

        def is_available(self):
            return True

        def _run_js_runtime(self, stdin):
            return otium.javascript(stdin)

    @register_preference(AppleJCP)
    def preference(provider, requests):
        return 2000

    return __version__


def stop(job, _):
    _stopped.add(job)
    return ''


class _Log:
    def __init__(self):
        self.errors = []

    def debug(self, text):
        pass

    def warning(self, text):
        self.errors.append(text)

    def error(self, text):
        self.errors.append(text)


def _open(arguments, **more):
    import yt_dlp
    options = yt_dlp.parse_options([a for a in arguments]).ydl_opts
    log = _Log()
    options.update(postprocessors=[], writethumbnail=False, forceprint={}, logger=log, noprogress=True, quiet=True, **more)
    return yt_dlp.YoutubeDL(options), log


def _guard(log, work):
    try:
        answer = work()
        if answer in (None, 'null'):
            raise RuntimeError('nothing came back')
        return answer
    except Stopped:
        raise
    except Exception as error:
        raise RuntimeError('\n'.join([*log.errors, str(error)])) from None


def entries(job, request):
    request = json.loads(request)
    ydl, log = _open(request['arguments'])
    with ydl:
        return json.dumps(_guard(log, lambda: ydl.sanitize_info(ydl.extract_info(request['link'], download=False))))


def stream(job, request):
    request = json.loads(request)
    ydl, log = _open(request['arguments'])
    with ydl:
        return json.dumps(_guard(log, lambda: ydl.sanitize_info(ydl.extract_info(request['link'], download=False))))


def download(job, request):
    """Saves picture and sound as they come. Joining them is the app's work."""
    request = json.loads(request)
    staging = request['staging']

    def watch(status):
        if job in _stopped:
            raise Stopped
        info = status['info_dict']
        total = status.get('total_bytes') or status.get('total_bytes_estimate')
        otium.line(job, f"OG|{info['format_id']}|{status.get('downloaded_bytes') or 0}|{total or 'NA'}")

    ydl, log = _open(request['arguments'], progress_hooks=[watch])

    def work():
        info = ydl.extract_info(request['link'], download=False)
        if info is None or info.get('is_live'):
            raise RuntimeError('does not pass filter')
        otium.line(job, f"OGI|{info.get('duration') or 'NA'}|{info.get('channel') or info.get('uploader') or 'NA'}|{info['title']}")
        parts = []
        for part in info.get('requested_formats') or [info]:
            name = os.path.join(staging, f"{part['format_id']}.{part['ext']}")
            whole = {**info, **part, 'requested_formats': None}
            if not os.path.exists(name):
                done, _ = ydl.dl(name, whole)
                if not done:
                    raise RuntimeError('the download did not finish')
            parts.append({'file': name, 'picture': part.get('vcodec') != 'none', 'sound': part.get('acodec') != 'none'})
        return json.dumps({
            'parts': parts, 'title': info['title'], 'name': os.path.basename(ydl.prepare_filename(info)),
            'channel': info.get('channel') or info.get('uploader'), 'artist': info.get('artist'), 'link': info.get('webpage_url'),
            'cover': next((t['url'] for t in reversed(info.get('thumbnails') or []) if '.jpg' in t['url']), info.get('thumbnail')),
        })

    try:
        with ydl:
            return _guard(log, work)
    finally:
        _stopped.discard(job)
