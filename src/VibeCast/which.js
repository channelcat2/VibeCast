// Which video the page of an app plays, and which channel it is from, so that each can have a filter of its own. It reads what the page has already,
// and asks the service for nothing. Used by filter.js, and by the menu.
window.__vibecastWhich ??= () => {
  const at = location.pathname, plain = s => typeof s === 'string' && /^[\w./~-]{1,80}$/.test(s) ? s : null;
  let video = null, series = null;
  try {
    if (location.hostname.endsWith('youtube.com')) {
      const player = document.querySelector('#movie_player');
      video = /^\/(watch|shorts\/|live\/)/.test(at) ? player?.getVideoData?.()?.video_id || null : null;
      const about = video && player.getPlayerResponse?.()?.videoDetails;
      if (about?.videoId === video) series = about?.channelId;
    } else if (location.hostname.endsWith('twitch.tv')) {
      const channel = a => a && new URL(a.href).pathname.split('/')[1]?.toLowerCase(), said = () => channel(document.querySelector('h1.tw-title')?.closest('a'));
      const recorded = /^\/videos\/(\d+)/.exec(at), clip = /^\/([^/]+)\/clip\/([^/]+)/.exec(at), live = /^\/(\w+)\/?$/.exec(at);
      if (recorded) [video, series] = [`v${recorded[1]}`, said()];
      else if (clip) [video, series] = [`c/${clip[2]}`, clip[1].toLowerCase()];
      else if (live && live[1] !== 'directory') [video, series] = [`live/${live[1].toLowerCase()}`, live[1].toLowerCase()];
    } else {
      const one = /\/(?:reels?|p|tv)\/([\w-]+)/.exec(at) || /^\/stories\/[^/]+\/(\d+)/.exec(at);
      video = one?.[1] ?? null;
    }
  } catch { /* Then it is not known. */ }
  return { video: plain(video), series: plain(video) && plain(series) };
};
