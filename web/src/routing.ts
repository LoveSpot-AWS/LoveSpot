/**
 * Điều hướng của web người dùng theo hash (không dùng router). Một chỗ duy nhất đọc và ghi hash:
 * #home, #places, #place/<id>, #feed, #itinerary, #plan/<id>, #profile, #account, #auth (#login), #register,
 * #chinh-sach (điều khoản và chính sách dữ liệu, BR-ACC-02; xem được khi chưa đăng nhập).
 * Hỗ trợ cả ?view=... cũ.
 */
export type View = 'home' | 'places' | 'place' | 'feed' | 'itinerary' | 'plan' | 'profile' | 'account' | 'auth' | 'love-corner' | 'policy';

export interface Route {
  view: View;
  /** Id của quán (#place/<id>) hoặc plan (#plan/<id>). */
  id?: string;
  /** #register: mở trang đăng nhập ở chế độ đăng ký. */
  register?: boolean;
}

export function parseRoute(): Route {
  if (typeof window === 'undefined') return { view: 'home' };
  const hash = window.location.hash.replace(/^#\/?/, '');
  const v = new URLSearchParams(window.location.search).get('view')?.toLowerCase();
  const [head, id] = hash.split('/');
  const key = (head || v || '').toLowerCase();

  switch (key) {
    case 'places':
    case 'map':
      return { view: 'places' };
    case 'place':
      return id ? { view: 'place', id } : { view: 'places' };
    case 'feed':
      return { view: 'feed' };
    case 'plan':
      return id ? { view: 'plan', id } : { view: 'profile' };
    case 'profile':
      return { view: 'profile' };
    case 'account':
      return { view: 'account' };
    case 'register':
      return { view: 'auth', register: true };
    case 'auth':
    case 'login':
      return { view: 'auth' };
    case 'itinerary':
    case 'recommend':
    case 'recommendation':
      return { view: 'itinerary' };
    case 'love-corner':
    case 'love':
    case 'lovecorner':
      return { view: 'love-corner' };
    case 'chinh-sach':
    case 'privacy':
    case 'policy':
      return { view: 'policy' };
    default:
      return { view: 'home' };
  }
}

export function routeHash(route: Route): string {
  if (route.view === 'home') return '';
  if (route.view === 'auth') return route.register ? '#register' : '#auth';
  if (route.view === 'love-corner') return '#love-corner';
  if (route.view === 'policy') return '#chinh-sach';
  if ((route.view === 'place' || route.view === 'plan') && route.id) return `#${route.view}/${encodeURIComponent(route.id)}`;
  return `#${route.view}`;
}

/** Chuyển trang: ghi hash (trình duyệt ghi lịch sử, nút back hoạt động); App lắng nghe hashchange. */
export function go(route: Route): void {
  const hash = routeHash(route);
  if (hash) {
    if (window.location.hash !== hash) window.location.hash = hash;
    else window.dispatchEvent(new HashChangeEvent('hashchange'));
  } else {
    window.history.pushState(null, '', window.location.pathname + window.location.search);
    window.dispatchEvent(new HashChangeEvent('hashchange'));
  }
  window.scrollTo({ top: 0 });
}
