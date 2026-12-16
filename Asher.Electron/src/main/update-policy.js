const APPROVED_RELEASE_PREFIX = '/MikeMequis/Asher/releases/download/';

export function isTrustedUpdateUrl(url) {
  if (typeof url !== 'string') {
    return false;
  }
  try {
    const parsed = new URL(url);
    return (
      parsed.protocol === 'https:' &&
      parsed.hostname === 'github.com' &&
      parsed.pathname.startsWith(APPROVED_RELEASE_PREFIX) &&
      parsed.pathname.toLowerCase().endsWith('.zip')
    );
  } catch {
    return false;
  }
}

export function validateUpdateDownload(requestedUrl, approvedUrl) {
  if (!isTrustedUpdateUrl(approvedUrl)) {
    return { ok: false, message: 'No approved update is available.' };
  }
  if (requestedUrl !== undefined && requestedUrl !== null && requestedUrl !== approvedUrl) {
    return { ok: false, message: 'Update download URL does not match the approved release.' };
  }
  return { ok: true, url: approvedUrl };
}
