import React, { useEffect, useState } from 'react';
import { ShieldAlert, Loader2, AlertCircle, CheckCircle2, Clock, LogOut, Send } from 'lucide-react';
import { useAuth } from '../../contexts/AuthContext';
import { APPEAL_MAX_LENGTH, MAX_APPEALS, appealSanction, getMySanctions, type Sanction } from '../../services/moderationApi';
import { errorText } from '../../services/errorText';

const dateTime = (iso: string) =>
  new Date(iso).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });

const APPEAL_STATUS: Record<string, { label: string; className: string }> = {
  pending: { label: 'Đang chờ xử lý', className: 'bg-[#FFF6E5] text-[#8A5A00] border-[#F2DDB0]' },
  accepted: { label: 'Được chấp nhận', className: 'bg-[#F1F7EE] text-[#3E6B34] border-[#CFE3C6]' },
  rejected: { label: 'Bị từ chối', className: 'bg-[#FDEEED] text-[#B83E4D] border-[#F4CBC6]' }
};

/**
 * Màn hình giới hạn (BR-MOD-09, UC-MOD-06): người bị khóa có thời hạn hoặc vĩnh viễn chỉ vào được màn hình này. Thấy lý do, thời hạn,
 * các lần kháng nghị và phản hồi (BR-MOD-16); gửi kháng nghị tối đa 3 lần mỗi xử phạt (BR-MOD-13), mỗi lúc một kháng nghị đang chờ.
 * Khóa có thời hạn do Staff xét, ban vĩnh viễn do Admin xét (BR-MOD-10).
 */
export const RestrictedPage: React.FC = () => {
  const { user, restriction, logout, refreshSession } = useAuth();
  const [sanctions, setSanctions] = useState<Sanction[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = async () => {
    setError(null);
    try {
      const all = await getMySanctions();
      // Chỉ xử phạt khóa tài khoản đang hiệu lực; cảnh cáo không chặn đăng nhập.
      setSanctions(all.filter((s) => s.inEffect && (s.type === 'suspend' || s.type === 'ban')));
    } catch (err) {
      setError(errorText(err, 'Không tải được thông tin xử phạt.'));
    }
  };

  useEffect(() => {
    void load();
  }, []);

  const banned = restriction?.type === 'ban' || sanctions?.some((s) => s.type === 'ban');

  return (
    <div className="min-h-screen bg-[#FAF7F2] text-[#2B1E1E] px-4 sm:px-6 py-10 sm:py-16">
      <main className="max-w-[720px] mx-auto">
        <div className="flex items-start gap-3 mb-6">
          <div className="w-11 h-11 rounded-full bg-[#FDEEED] text-[#B83E4D] flex items-center justify-center shrink-0">
            <ShieldAlert className="w-5 h-5" />
          </div>
          <div>
            <h1 className="font-playfair text-2xl sm:text-3xl font-bold">
              {banned ? 'Tài khoản bị khóa vĩnh viễn' : 'Tài khoản đang bị khóa có thời hạn'}
            </h1>
            <p className="text-sm text-[#7A5E61] mt-1">
              {user?.email ? `${user.email}. ` : ''}
              Trong thời gian này bạn chỉ xem được thông tin xử phạt và gửi kháng nghị.
            </p>
          </div>
        </div>

        {restriction && (
          <section aria-label="Tóm tắt" className="p-4 sm:p-5 bg-white border border-[#EBDAD7] rounded-2xl mb-5 text-sm">
            <p>
              <span className="text-[#7A5E61]">Lý do: </span>
              <span className="font-semibold">{restriction.reason}</span>
            </p>
            <p className="mt-1">
              <span className="text-[#7A5E61]">Từ: </span>
              {dateTime(restriction.startAt)}
              <span className="text-[#7A5E61]"> · Đến: </span>
              <span className="font-semibold">{restriction.endAt ? dateTime(restriction.endAt) : 'Vĩnh viễn'}</span>
            </p>
            {restriction.endAt && (
              <p className="text-xs text-[#7A5E61] mt-2">Hết thời hạn, tài khoản tự mở lại; đăng nhập lại để dùng tiếp.</p>
            )}
          </section>
        )}

        {error && (
          <div role="alert" className="mb-5 p-3 bg-[#FDEEED] border border-[#F4CBC6] rounded-xl text-xs text-[#B83E4D] flex items-center gap-2">
            <AlertCircle className="w-4 h-4 shrink-0" />
            {error}
            <button type="button" onClick={load} className="ml-auto underline font-semibold cursor-pointer">
              Thử lại
            </button>
          </div>
        )}

        {!sanctions && !error && (
          <div className="flex items-center gap-2 text-sm text-[#7A5E61] py-6">
            <Loader2 className="w-4 h-4 animate-spin" /> Đang tải...
          </div>
        )}

        {sanctions?.length === 0 && (
          <div className="p-4 bg-white border border-[#EBDAD7] rounded-2xl text-sm">
            <p>Không còn xử phạt nào đang hiệu lực.</p>
            <button
              type="button"
              onClick={() => refreshSession()}
              className="mt-3 px-4 py-2 bg-[#2B1E1E] text-white rounded-lg text-xs font-semibold uppercase tracking-wider cursor-pointer"
            >
              Vào lại ứng dụng
            </button>
          </div>
        )}

        <ul className="flex flex-col gap-4">
          {sanctions?.map((s) => (
            <li key={s.id}>
              <SanctionCard sanction={s} onAppealed={load} />
            </li>
          ))}
        </ul>

        <button
          type="button"
          onClick={() => logout()}
          className="mt-8 inline-flex items-center gap-1.5 text-xs text-[#7A5E61] hover:text-[#2B1E1E] cursor-pointer"
        >
          <LogOut className="w-3.5 h-3.5" /> Đăng xuất
        </button>
      </main>
    </div>
  );
};

const SanctionCard: React.FC<{ sanction: Sanction; onAppealed: () => Promise<void> }> = ({ sanction, onAppealed }) => {
  const [content, setContent] = useState('');
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [sent, setSent] = useState(false);

  const used = Number(sanction.appealsUsed);
  const left = Math.max(0, MAX_APPEALS - used);
  const pending = sanction.appeals.some((a) => a.status === 'pending');
  const canAppeal = left > 0 && !pending;
  const handler = sanction.type === 'ban' ? 'Admin' : 'Staff';

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    const text = content.trim();
    if (!text) {
      setError('Vui lòng nhập nội dung kháng nghị.');
      return;
    }
    setSending(true);
    setError(null);
    try {
      await appealSanction(sanction.id, text);
      setContent('');
      setSent(true);
      await onAppealed();
    } catch (err) {
      setError(errorText(err, 'Không gửi được kháng nghị.'));
    } finally {
      setSending(false);
    }
  };

  return (
    <article className="p-4 sm:p-5 bg-white border border-[#EBDAD7] rounded-2xl" aria-label={`Xử phạt: ${sanction.violationName}`}>
      <div className="flex flex-wrap items-center gap-2 text-xs">
        <span className="px-2 py-0.5 rounded-full bg-[#4D1F22] text-white font-semibold">
          {sanction.type === 'ban' ? 'Khóa vĩnh viễn' : 'Khóa có thời hạn'}
        </span>
        <span className="text-[#7A5E61]">{sanction.violationName}</span>
      </div>
      <p className="text-sm mt-3">{sanction.reason}</p>
      <p className="text-xs text-[#7A5E61] mt-2 inline-flex items-center gap-1">
        <Clock className="w-3.5 h-3.5" />
        {dateTime(sanction.startAt)} – {sanction.endAt ? dateTime(sanction.endAt) : 'vĩnh viễn'}
      </p>

      {sanction.appeals.length > 0 && (
        <div className="mt-4">
          <h3 className="text-xs font-semibold uppercase tracking-wider text-[#4D1F22] mb-2">Kháng nghị đã gửi</h3>
          <ol className="flex flex-col gap-2">
            {sanction.appeals.map((a, i) => {
              const status = APPEAL_STATUS[a.status] ?? APPEAL_STATUS.pending;
              return (
                <li key={a.id} className="p-3 rounded-lg bg-[#FAF7F2] text-xs">
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-[#7A5E61]">
                      Lần {i + 1} · {dateTime(a.createdAt)}
                    </span>
                    <span className={`px-2 py-0.5 rounded-full border ${status.className}`}>{status.label}</span>
                  </div>
                  <p className="mt-1.5 whitespace-pre-line">{a.content}</p>
                  {a.response && (
                    <p className="mt-1.5 text-[#4D1F22]">
                      <span className="font-semibold">Phản hồi: </span>
                      {a.response}
                    </p>
                  )}
                </li>
              );
            })}
          </ol>
        </div>
      )}

      <div className="mt-4 pt-4 border-t border-[#EBDAD7]">
        <p className="text-xs text-[#7A5E61]">
          Kháng nghị do {handler} xét. Đã dùng {used}/{MAX_APPEALS} lần
          {left > 0 ? `, còn ${left} lần.` : '.'}
        </p>
        {sent && (
          <p className="mt-2 text-xs text-[#3E6B34] inline-flex items-center gap-1">
            <CheckCircle2 className="w-3.5 h-3.5" /> Đã gửi kháng nghị. Kết quả sẽ hiện ở đây.
          </p>
        )}
        {pending && <p className="mt-2 text-xs text-[#8A5A00]">Đang có một kháng nghị chờ xử lý; chờ kết quả rồi mới gửi tiếp được.</p>}
        {!pending && left === 0 && <p className="mt-2 text-xs text-[#B83E4D]">Đã kháng nghị đủ {MAX_APPEALS} lần cho xử phạt này.</p>}

        {canAppeal && (
          <form onSubmit={submit} className="mt-3 flex flex-col gap-2">
            <label htmlFor={`appeal-${sanction.id}`} className="text-xs font-medium uppercase tracking-wider text-[#4D1F22]">
              Nội dung kháng nghị
            </label>
            <textarea
              id={`appeal-${sanction.id}`}
              rows={4}
              maxLength={APPEAL_MAX_LENGTH}
              value={content}
              onChange={(e) => setContent(e.target.value)}
              placeholder="Trình bày vì sao bạn cho rằng xử phạt chưa đúng."
              className="w-full p-3 bg-white border border-[#E5DFD5] rounded-lg text-sm focus:outline-none focus:border-[#4D1F22]"
            />
            <div className="flex items-center justify-between text-[11px] text-[#9C8B8E]">
              <span>
                {content.length}/{APPEAL_MAX_LENGTH}
              </span>
              <button
                type="submit"
                disabled={sending}
                className="inline-flex items-center gap-1.5 px-4 py-2 bg-[#2B1E1E] text-white rounded-lg text-xs font-semibold uppercase tracking-wider disabled:opacity-60 cursor-pointer"
              >
                {sending ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Send className="w-3.5 h-3.5" />}
                Gửi kháng nghị
              </button>
            </div>
            {error && (
              <p role="alert" className="text-xs text-[#B83E4D]">
                {error}
              </p>
            )}
          </form>
        )}
      </div>
    </article>
  );
};
