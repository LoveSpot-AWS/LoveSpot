/**
 * Khung chat trợ lý Lovespot nổi góc phải màn hình (BR-AI-20..23).
 * - Chỉ trả lời từ dữ liệu địa điểm của Lovespot; ngoài phạm vi thì câu từ chối cố định (BR-AI-21).
 * - Member không giới hạn; Guest hết số câu trong ngày thì mời đăng nhập (BR-AI-22, AI_CHAT_LOGIN_REQUIRED).
 * - Member: lịch sử lưu trên hệ thống, xem lại và xóa được. Guest: lịch sử chỉ trong trình duyệt này (BR-AI-23).
 * - Shop, Staff, Admin không thấy khung chat (BR-AI-11).
 */
import React, { useCallback, useEffect, useRef, useState } from 'react';
import { ArrowUp, History, LogIn, MapPin, MessageCircle, SquarePen, Trash2, X, ChevronLeft } from 'lucide-react';
import { useAuth } from '../../contexts/AuthContext';
import { ApiError } from '../../services/apiClient';
import {
  CHAT_MESSAGE_MAX,
  ChatConversation,
  ChatPlace,
  ChatTurn,
  deleteChatConversation,
  getChatConversation,
  listChatConversations,
  sendChat
} from '../../services/chatApi';
import { aiPlaceToRestaurant, priceText } from '../../services/mappers';
import type { Restaurant } from '../../types';

interface UiMessage {
  id: string;
  role: 'user' | 'assistant';
  content: string;
  places: ChatPlace[];
  /** Câu từ chối (BR-AI-21) hoặc lỗi: hiện nhạt hơn. */
  muted?: boolean;
}

interface ChatWidgetProps {
  onSelectRestaurant: (restaurant: Restaurant) => void;
  onLogin: () => void;
}

const GUEST_KEY = 'lovespot.chat.guest.v1';
const CONVERSATION_KEY = 'lovespot.chat.conversation';
/** Bấm "Đăng nhập" từ khung chat: nhớ câu đang gõ để đăng nhập xong mở lại khung chat (trong 30 phút). */
const RESUME_KEY = 'lovespot.chat.resume';
const RESUME_TTL_MS = 30 * 60 * 1000;
const GUEST_KEEP = 40;

const SUGGESTIONS = [
  'Quán cà phê yên tĩnh để nói chuyện?',
  'Gợi ý chỗ hẹn hò lãng mạn có view đẹp',
  'Ăn tối dưới 200k ở Quận 1?'
];

function readStorage<T>(storage: () => Storage, key: string, fallback: T): T {
  try {
    const raw = storage().getItem(key);
    return raw ? (JSON.parse(raw) as T) : fallback;
  } catch {
    return fallback;
  }
}

function writeStorage(storage: () => Storage, key: string, value: unknown) {
  try {
    if (value === null) storage().removeItem(key);
    else storage().setItem(key, JSON.stringify(value));
  } catch {
    // Trình duyệt chặn storage: vẫn chat được, chỉ không nhớ sau khi tải lại.
  }
}

const newId = () => Math.random().toString(36).slice(2);

function errorText(err: unknown): string {
  if (err instanceof ApiError) {
    if (err.status === 503) return 'Trợ lý đang bận. Thử lại sau ít phút nhé.';
    return err.message;
  }
  return 'Không gửi được tin nhắn. Thử lại sau nhé.';
}

export const ChatWidget: React.FC<ChatWidgetProps> = ({ onSelectRestaurant, onLogin }) => {
  const { user, isAuthenticated } = useAuth();
  const isMember = isAuthenticated && user?.role?.toLowerCase() === 'member';
  const hidden = isAuthenticated && !isMember;

  const [open, setOpen] = useState(false);
  const [view, setView] = useState<'chat' | 'history'>('chat');
  const [messages, setMessages] = useState<UiMessage[]>([]);
  const [conversationId, setConversationId] = useState<string | null>(null);
  const [input, setInput] = useState('');
  const [sending, setSending] = useState(false);
  const [conversations, setConversations] = useState<ChatConversation[] | null>(null);
  const [historyError, setHistoryError] = useState<string | null>(null);
  /** Guest: số câu còn hỏi được hôm nay (BR-AI-22); null khi chưa biết hoặc là Member. */
  const [guestLeft, setGuestLeft] = useState<number | null>(null);
  /** Guest hết số câu trong ngày: thay ô nhập bằng lời mời đăng nhập. */
  const [loginRequired, setLoginRequired] = useState(false);

  const listRef = useRef<HTMLDivElement>(null);
  const inputRef = useRef<HTMLTextAreaElement>(null);

  // Đổi người dùng (đăng nhập, đăng xuất): nạp lại lịch sử đúng người.
  useEffect(() => {
    setView('chat');
    setConversations(null);
    setGuestLeft(null);
    setLoginRequired(false);
    if (isMember) {
      // Vừa đăng nhập từ khung chat (cùng trang đăng nhập của web): mở lại khung chat với câu đang hỏi dở.
      const resume = readStorage<{ input: string; at: number } | null>(() => sessionStorage, RESUME_KEY, null);
      writeStorage(() => sessionStorage, RESUME_KEY, null);
      if (resume && Date.now() - resume.at < RESUME_TTL_MS) {
        setInput(resume.input);
        setOpen(true);
      }

      const saved = readStorage<string | null>(() => sessionStorage, CONVERSATION_KEY, null);
      setMessages([]);
      setConversationId(saved);
      if (saved) {
        getChatConversation(saved)
          .then((c) => setMessages(c.messages.map((m) => ({ ...m, muted: false }))))
          .catch(() => {
            setConversationId(null);
            writeStorage(() => sessionStorage, CONVERSATION_KEY, null);
          });
      }
    } else {
      setConversationId(null);
      setMessages(readStorage<UiMessage[]>(() => localStorage, GUEST_KEY, []));
    }
  }, [isMember, user?.id]);

  // Guest: nhớ lịch sử trong trình duyệt này.
  useEffect(() => {
    if (!isMember) writeStorage(() => localStorage, GUEST_KEY, messages.slice(-GUEST_KEEP));
  }, [messages, isMember]);

  useEffect(() => {
    if (!open) return;
    const t = window.setTimeout(() => inputRef.current?.focus(), 50);
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && setOpen(false);
    window.addEventListener('keydown', onKey);
    return () => {
      window.clearTimeout(t);
      window.removeEventListener('keydown', onKey);
    };
  }, [open, isMember]);

  useEffect(() => {
    listRef.current?.scrollTo({ top: listRef.current.scrollHeight, behavior: 'smooth' });
  }, [messages, sending]);

  const send = useCallback(
    async (text: string) => {
      const message = text.trim();
      if (!message || sending) return;
      const history: ChatTurn[] = messages
        .filter((m) => !m.muted)
        .map((m) => ({ role: m.role, content: m.content }));
      setMessages((prev) => [...prev, { id: newId(), role: 'user', content: message, places: [] }]);
      setInput('');
      setSending(true);
      try {
        const reply = await sendChat(message, isMember ? conversationId : null, isMember ? undefined : history);
        setGuestLeft(reply.guestChatsRemaining ?? null);
        if (reply.conversationId && reply.conversationId !== conversationId) {
          setConversationId(reply.conversationId);
          writeStorage(() => sessionStorage, CONVERSATION_KEY, reply.conversationId);
          setConversations(null);
        }
        setMessages((prev) => [
          ...prev,
          { id: newId(), role: 'assistant', content: reply.answer, places: reply.places, muted: !reply.inScope }
        ]);
      } catch (err) {
        if (err instanceof ApiError && err.errorCode === 'AI_CHAT_LOGIN_REQUIRED') {
          // BR-AI-22: Guest hết số câu hôm nay. Bỏ câu vừa gõ khỏi khung (không được trả lời), mời đăng nhập.
          setMessages((prev) => prev.slice(0, -1));
          setInput(message);
          setGuestLeft(0);
          setLoginRequired(true);
          return;
        }
        setMessages((prev) => [...prev, { id: newId(), role: 'assistant', content: errorText(err), places: [], muted: true }]);
      } finally {
        setSending(false);
        inputRef.current?.focus();
      }
    },
    [messages, sending, isMember, conversationId]
  );

  /** Dùng chung trang đăng nhập của web; đăng nhập xong khung chat tự mở lại (xem RESUME_KEY). */
  const goLogin = () => {
    writeStorage(() => sessionStorage, RESUME_KEY, { input, at: Date.now() });
    setOpen(false);
    onLogin();
  };

  const newChat = () => {
    setMessages([]);
    setConversationId(null);
    writeStorage(() => sessionStorage, CONVERSATION_KEY, null);
    setView('chat');
  };

  const openHistory = async () => {
    setView('history');
    setHistoryError(null);
    try {
      setConversations(await listChatConversations());
    } catch (err) {
      setHistoryError(errorText(err));
    }
  };

  const openConversation = async (id: string) => {
    try {
      const c = await getChatConversation(id);
      setMessages(c.messages.map((m) => ({ ...m, muted: false })));
      setConversationId(id);
      writeStorage(() => sessionStorage, CONVERSATION_KEY, id);
      setView('chat');
    } catch (err) {
      setHistoryError(errorText(err));
    }
  };

  const removeConversation = async (id: string) => {
    try {
      await deleteChatConversation(id);
      setConversations((prev) => prev?.filter((c) => c.id !== id) ?? null);
      if (id === conversationId) newChat();
    } catch (err) {
      setHistoryError(errorText(err));
    }
  };

  if (hidden) return null;

  return (
    <>
      {!open && (
        <button
          type="button"
          onClick={() => setOpen(true)}
          aria-label="Mở trợ lý Lovespot"
          className="fixed bottom-6 right-6 z-40 flex items-center gap-2 rounded-full bg-[#B83E4D] pl-4 pr-5 h-14 text-white shadow-lg shadow-[#B83E4D]/30 transition-transform duration-150 hover:bg-[#982E3D] active:scale-[0.97]"
        >
          <MessageCircle className="h-6 w-6" />
          <span className="text-sm font-semibold">Hỏi trợ lý</span>
        </button>
      )}

      {open && (
        <section
          role="dialog"
          aria-label="Trợ lý Lovespot"
          className="fixed z-[60] sm:z-40 inset-0 sm:inset-auto sm:bottom-6 sm:right-6 sm:w-[400px] sm:h-[min(680px,calc(100vh-48px))] flex flex-col bg-white sm:rounded-2xl border border-[#EBDAD7] shadow-2xl overflow-hidden"
        >
          {!isMember && (
            <div className="flex items-center justify-between gap-3 border-b border-[#EBDAD7] px-4 py-2.5 text-[13px] text-[#7A5E61]">
              <span>Đăng nhập để lưu lịch sử chat.</span>
              <button
                type="button"
                onClick={goLogin}
                className="inline-flex items-center gap-1.5 rounded-full border border-[#EBDAD7] px-3 py-1 font-medium text-[#4D1F22] hover:bg-[#F9EEEB]"
              >
                <LogIn className="h-3.5 w-3.5" /> Đăng nhập
              </button>
            </div>
          )}

          <header className="flex items-center gap-1 px-3 py-2.5">
            {view === 'history' ? (
              <button type="button" onClick={() => setView('chat')} aria-label="Quay lại" className="icon-btn">
                <ChevronLeft className="h-5 w-5" />
              </button>
            ) : (
              <span className="flex h-8 w-8 items-center justify-center rounded-full bg-[#F9EEEB] text-[#B83E4D]">
                <MessageCircle className="h-4 w-4" />
              </span>
            )}
            <h2 className="ml-1.5 flex-1 text-[15px] font-semibold text-[#4D1F22]">
              {view === 'history' ? 'Lịch sử trò chuyện' : 'Trợ lý Lovespot'}
            </h2>
            {view === 'chat' && messages.length > 0 && (
              <button type="button" onClick={newChat} aria-label="Cuộc trò chuyện mới" title="Cuộc trò chuyện mới" className="icon-btn">
                <SquarePen className="h-[18px] w-[18px]" />
              </button>
            )}
            {isMember && view === 'chat' && (
              <button type="button" onClick={openHistory} aria-label="Lịch sử trò chuyện" title="Lịch sử trò chuyện" className="icon-btn">
                <History className="h-[18px] w-[18px]" />
              </button>
            )}
            <button type="button" onClick={() => setOpen(false)} aria-label="Đóng" className="icon-btn">
              <X className="h-5 w-5" />
            </button>
          </header>

          {view === 'history' ? (
            <div className="flex-1 overflow-y-auto px-3 pb-3">
              {historyError && <p className="px-2 py-3 text-sm text-[#B83E4D]">{historyError}</p>}
              {conversations === null && !historyError && <p className="px-2 py-3 text-sm text-[#7A5E61]">Đang tải…</p>}
              {conversations?.length === 0 && <p className="px-2 py-3 text-sm text-[#7A5E61]">Chưa có cuộc trò chuyện nào.</p>}
              <ul className="space-y-1">
                {conversations?.map((c) => (
                  <li key={c.id} className="group flex items-center gap-2 rounded-xl hover:bg-[#FFF9F7]">
                    <button type="button" onClick={() => openConversation(c.id)} className="flex-1 min-w-0 px-3 py-2.5 text-left">
                      <p className={`truncate text-sm ${c.id === conversationId ? 'font-semibold text-[#B83E4D]' : 'text-[#30282A]'}`}>{c.title}</p>
                      <p className="text-xs text-[#7A5E61]">{new Date(c.updatedAt ?? c.createdAt).toLocaleString('vi-VN')}</p>
                    </button>
                    <button
                      type="button"
                      onClick={() => removeConversation(c.id)}
                      aria-label={`Xóa "${c.title}"`}
                      className="icon-btn mr-1 opacity-60 group-hover:opacity-100"
                    >
                      <Trash2 className="h-4 w-4" />
                    </button>
                  </li>
                ))}
              </ul>
            </div>
          ) : (
            <div ref={listRef} className="flex-1 overflow-y-auto px-4 pb-4">
              {messages.length === 0 ? (
                <div className="flex h-full flex-col items-center justify-center text-center px-4">
                  <h3 className="font-clarkson-serif text-[26px] leading-tight text-[#4D1F22]">Hỏi trợ lý Lovespot</h3>
                  <p className="mt-2 text-sm text-[#7A5E61]">Tìm quán, so giá, chọn chỗ hẹn hò từ dữ liệu của Lovespot.</p>
                  <div className="mt-5 flex w-full flex-col gap-2">
                    {SUGGESTIONS.map((s) => (
                      <button
                        key={s}
                        type="button"
                        onClick={() => send(s)}
                        className="rounded-xl border border-[#EBDAD7] px-3.5 py-2.5 text-left text-sm text-[#30282A] hover:border-[#B83E4D] hover:bg-[#FFF9F7]"
                      >
                        {s}
                      </button>
                    ))}
                  </div>
                </div>
              ) : (
                <ol className="space-y-3 pt-1">
                  {messages.map((m) => (
                    <li key={m.id} className={m.role === 'user' ? 'flex justify-end' : 'flex flex-col items-start'}>
                      <p
                        className={
                          m.role === 'user'
                            ? 'max-w-[85%] whitespace-pre-wrap rounded-2xl rounded-br-md bg-[#B83E4D] px-3.5 py-2 text-sm text-white'
                            : `max-w-[92%] whitespace-pre-wrap rounded-2xl rounded-bl-md px-3.5 py-2 text-sm ${m.muted ? 'bg-[#F4F1F0] text-[#7A5E61]' : 'bg-[#F9EEEB] text-[#30282A]'}`
                        }
                      >
                        {m.content}
                      </p>
                      {m.places.length > 0 && (
                        <div className="mt-2 flex w-full flex-col gap-1.5">
                          {m.places.map((p) => (
                            <button
                              key={p.id}
                              type="button"
                              onClick={() => {
                                // Điện thoại: khung chat che cả màn hình, đóng lại để thấy chi tiết quán.
                                if (window.matchMedia('(max-width: 639px)').matches) setOpen(false);
                                onSelectRestaurant(aiPlaceToRestaurant(p));
                              }}
                              className="flex items-start gap-2.5 rounded-xl border border-[#EBDAD7] bg-white px-3 py-2 text-left hover:border-[#B83E4D]"
                            >
                              <MapPin className="mt-0.5 h-4 w-4 shrink-0 text-[#B83E4D]" />
                              <span className="min-w-0">
                                <span className="block truncate text-sm font-semibold text-[#4D1F22]">{p.name}</span>
                                <span className="block truncate text-xs text-[#7A5E61]">
                                  {p.category} · {priceText(p.priceMin == null ? null : Number(p.priceMin), p.priceMax == null ? null : Number(p.priceMax))}
                                </span>
                                <span className="block truncate text-xs text-[#7A5E61]">{p.address}</span>
                              </span>
                            </button>
                          ))}
                        </div>
                      )}
                    </li>
                  ))}
                  {sending && (
                    <li className="flex items-center gap-2 text-sm text-[#7A5E61]" aria-live="polite">
                      <span className="flex gap-1">
                        <span className="h-1.5 w-1.5 animate-bounce rounded-full bg-[#B83E4D] [animation-delay:-0.2s]" />
                        <span className="h-1.5 w-1.5 animate-bounce rounded-full bg-[#B83E4D] [animation-delay:-0.1s]" />
                        <span className="h-1.5 w-1.5 animate-bounce rounded-full bg-[#B83E4D]" />
                      </span>
                      Đang tìm trong dữ liệu Lovespot…
                    </li>
                  )}
                </ol>
              )}
            </div>
          )}

          {view === 'chat' && loginRequired && !isMember && (
            <footer className="px-3 pb-3">
              <div className="rounded-2xl border border-[#EBDAD7] bg-[#FFF9F7] px-4 py-4 text-center">
                <p className="text-sm font-semibold text-[#4D1F22]">Bạn đã hết câu hỏi miễn phí hôm nay</p>
                <p className="mt-1 text-[13px] text-[#7A5E61]">
                  Đăng nhập để tiếp tục chat với trợ lý, không giới hạn và được lưu lịch sử.
                </p>
                <button
                  type="button"
                  onClick={goLogin}
                  className="mt-3 inline-flex items-center gap-2 rounded-full bg-[#B83E4D] px-5 py-2.5 text-sm font-semibold text-white hover:bg-[#982E3D]"
                >
                  <LogIn className="h-4 w-4" /> Đăng nhập
                </button>
              </div>
            </footer>
          )}

          {view === 'chat' && !(loginRequired && !isMember) && (
            <footer className="px-3 pb-3">
              <form
                onSubmit={(e) => {
                  e.preventDefault();
                  send(input);
                }}
                className="flex items-end gap-2 rounded-[24px] border border-[#EBDAD7] bg-white py-1.5 pl-4 pr-1.5 shadow-sm focus-within:border-[#B83E4D]"
              >
                <textarea
                  ref={inputRef}
                  value={input}
                  onChange={(e) => setInput(e.target.value.slice(0, CHAT_MESSAGE_MAX))}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) {
                      e.preventDefault();
                      send(input);
                    }
                  }}
                  rows={1}
                  placeholder="Hỏi về quán, địa điểm hẹn hò…"
                  aria-label="Tin nhắn"
                  className="max-h-28 flex-1 resize-none bg-transparent py-2 text-base sm:text-sm text-[#30282A] outline-none placeholder:text-[#A89396] field-sizing-content"
                />
                <button
                  type="submit"
                  disabled={!input.trim() || sending}
                  aria-label="Gửi"
                  className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-[#30282A] text-white transition-colors hover:bg-[#B83E4D] disabled:bg-[#DDD3D1]"
                >
                  <ArrowUp className="h-[18px] w-[18px]" />
                </button>
              </form>
              <p className="mt-2 px-2 text-center text-[11px] leading-snug text-[#7A5E61]">
                Trợ lý chỉ trả lời từ dữ liệu địa điểm của Lovespot và có thể nhầm.
                {!isMember && guestLeft !== null && guestLeft <= 3 && (
                  <span className="block font-medium text-[#B83E4D]">
                    Còn {guestLeft} câu hỏi hôm nay, đăng nhập để chat không giới hạn.
                  </span>
                )}
              </p>
            </footer>
          )}
        </section>
      )}
    </>
  );
};
