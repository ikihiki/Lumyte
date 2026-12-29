"""Bounded transport retries; callers still validate sizes and pinned digests."""
import ssl
import time
import urllib.error
import urllib.request


def read_url(url, timeout, maximum=None):
    for attempt in range(3):
        try:
            with urllib.request.urlopen(url, timeout=timeout) as response:
                return response.read() if maximum is None else response.read(maximum)
        except urllib.error.HTTPError as error:
            error.close()
            if error.code not in (429, 500, 502, 503, 504) or attempt == 2:
                raise
        except urllib.error.URLError as error:
            if isinstance(error.reason, ssl.SSLCertVerificationError) or attempt == 2:
                raise
        except (TimeoutError, ConnectionError):
            if attempt == 2:
                raise
        time.sleep(attempt + 1)
