#!/usr/bin/env python3
"""Create one ordinary temporary demo and check its day plan and guide via loopback."""
import html
import http.cookiejar
import re
import sys
import urllib.error
import urllib.parse
import urllib.request


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def main():
    # The app sees HTTPS through the trusted loopback proxy headers. Allow secure
    # cookies only for this isolated HTTP test client; no cookie is displayed.
    public = sys.argv[1:] == ['--public']
    if sys.argv[1:] not in ([], ['--public']):
        raise ValueError('Use --public or no arguments.')
    policy = http.cookiejar.DefaultCookiePolicy(secure_protocols=('https',) if public else ('http', 'https'))
    jar = http.cookiejar.CookieJar(policy)
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}),
                                         urllib.request.HTTPCookieProcessor(jar), NoRedirect())
    base = 'https://demo.kylesplanner.co.uk' if public else 'http://127.0.0.1:5081'
    headers = {} if public else {'Host': 'demo.kylesplanner.co.uk', 'X-Forwarded-Proto': 'https', 'X-Forwarded-For': '192.0.2.210'}

    def request(path, data=None):
        request = urllib.request.Request(base + path, data=data, headers=headers)
        try:
            with opener.open(request, timeout=30) as response:
                return response.status, response.headers, response.read(2 * 1024 * 1024)
        except urllib.error.HTTPError as error:
            return error.code, error.headers, b''

    code, _, content = request('/Demo')
    if code != 200:
        raise ValueError('The demo landing page did not load.')
    page = content.decode('utf-8')
    def field(name):
        match = re.search(r'name="' + re.escape(name) + r'"[^>]*value="([^"]+)"', page)
        if not match:
            raise ValueError('The demo start form is incomplete.')
        return html.unescape(match.group(1))
    body = urllib.parse.urlencode({'CreationToken': field('CreationToken'),
                                   '__RequestVerificationToken': field('__RequestVerificationToken'),
                                   'Destination': 'day'}).encode()
    code, response_headers, _ = request('/Demo/Start', body)
    if code != 302 or response_headers.get('Location') != '/Plans/Day':
        raise ValueError('A temporary demo session could not start.')
    for path, expected in (('/Plans/Day', b'Day Plan'), ('/Demo/Guide', b'Things to try'),
                           ('/Routines/Search', b'Routine')):
        code, _, content = request(path)
        if code != 200 or expected not in content:
            raise ValueError('A temporary demo page did not load.')
    print(('Public' if public else 'Loopback') + ' temporary demo started and its day plan, guide and routines loaded successfully.')
    print('The test session will expire under the normal demo lifetime policy.')


if __name__ == '__main__':
    try:
        main()
    except (OSError, UnicodeError, ValueError, urllib.error.URLError):
        print('The live demo acceptance did not complete; inspect demo health.')
        raise SystemExit(1)
