import React, { useEffect, useState } from 'react';
import { Loader2, ShieldCheck, Heart, Calendar, ExternalLink } from 'lucide-react';
import { useAuth } from '../../contexts/AuthContext';
import {
  acceptPolicy,
  completeProfile,
  getGenders,
  getInterests,
  getPolicy,
  Gender,
  Interest,
  Policy
} from '../../services/authApi';

/**
 * Bước sau khi đăng nhập lần đầu: hoàn tất hồ sơ Member và đồng ý chính sách (BR-ACC-01, 02, 14, 15);
 * hoặc chỉ đồng ý phiên bản chính sách mới (BR-ADM-15) khi đã có hồ sơ.
 */
interface OnboardingPageProps {
  mode: 'profile' | 'consent';
  onDone: () => void;
}

const MIN_AGE = 18;

function isAdult(birthDate: string): boolean {
  const d = new Date(birthDate);
  if (Number.isNaN(d.getTime())) return false;
  const now = new Date();
  const age = now.getFullYear() - d.getFullYear() - (now < new Date(now.getFullYear(), d.getMonth(), d.getDate()) ? 1 : 0);
  return age >= MIN_AGE;
}

export const OnboardingPage: React.FC<OnboardingPageProps> = ({ mode, onDone }) => {
  const { refreshSession, logout } = useAuth();
  const [policy, setPolicy] = useState<Policy | null>(null);
  const [genders, setGenders] = useState<Gender[]>([]);
  const [interests, setInterests] = useState<Interest[]>([]);
  const [fullName, setFullName] = useState(() => {
    try {
      return sessionStorage.getItem('lovespot.pendingName') ?? '';
    } catch {
      return '';
    }
  });
  const [birthDate, setBirthDate] = useState('');
  const [genderId, setGenderId] = useState<number | null>(null);
  const [seeking, setSeeking] = useState<number[]>([]);
  const [interestIds, setInterestIds] = useState<number[]>([]);
  const [agreed, setAgreed] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  useEffect(() => {
    getPolicy().then(setPolicy).catch(() => setPolicy({ version: null, url: null }));
    if (mode === 'profile') {
      getGenders().then(setGenders).catch(() => setGenders([]));
      getInterests().then(setInterests).catch(() => setInterests([]));
    }
  }, [mode]);

  const toggle = (list: number[], id: number) => (list.includes(id) ? list.filter((x) => x !== id) : [...list, id]);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    if (!policy?.version) {
      setError('Chưa tải được phiên bản chính sách. Vui lòng thử lại.');
      return;
    }
    if (!agreed) {
      setError('Bạn cần đồng ý điều khoản và chính sách dữ liệu để tiếp tục.');
      return;
    }
    if (mode === 'profile') {
      if (fullName.trim().length < 1) return setError('Vui lòng nhập họ tên.');
      if (!birthDate || !isAdult(birthDate)) return setError('Bạn cần đủ 18 tuổi để dùng LoveSpot.');
      if (genderId === null) return setError('Vui lòng chọn giới tính.');
      if (seeking.length === 0) return setError('Chọn ít nhất một giới tính bạn muốn tìm.');
    }

    setSubmitting(true);
    try {
      if (mode === 'profile') {
        await completeProfile({
          fullName: fullName.trim(),
          birthDate,
          genderId: genderId!,
          seekingGenderIds: seeking,
          interestTagIds: interestIds,
          policyVersion: policy.version
        });
        try {
          sessionStorage.removeItem('lovespot.pendingName');
        } catch {
          // Bỏ qua.
        }
      } else {
        await acceptPolicy(policy.version);
      }
      await refreshSession();
      onDone();
    } catch (err: any) {
      setError(err?.message || 'Không lưu được, vui lòng thử lại.');
    } finally {
      setSubmitting(false);
    }
  };

  const chip = (active: boolean) =>
    `px-3 py-1.5 rounded-full border text-xs transition-colors cursor-pointer ${
      active ? 'bg-[#B83E4D] border-[#B83E4D] text-white' : 'bg-white border-[#E5DFD5] text-[#4D1F22] hover:border-[#B83E4D]'
    }`;

  return (
    <div className="min-h-screen bg-[#FAF7F2] text-[#2B1E1E] flex items-center justify-center px-4 py-12">
      <form
        onSubmit={submit}
        noValidate
        className="w-full max-w-[560px] bg-white/90 border border-[#E5DFD5] rounded-2xl shadow-sm p-6 sm:p-8 space-y-5"
      >
        <div>
          <span className="text-[10px] font-mono uppercase tracking-widest text-[#B83E4D] font-bold">
            {mode === 'profile' ? 'Bước cuối' : 'Chính sách mới'}
          </span>
          <h1 className="font-playfair text-2xl sm:text-3xl text-[#4D1F22] mt-1">
            {mode === 'profile' ? 'Hoàn tất hồ sơ của bạn' : 'Đồng ý chính sách cập nhật'}
          </h1>
          <p className="text-xs text-[#7A5E61] mt-1.5">
            {mode === 'profile'
              ? 'Thông tin giúp LoveSpot gợi ý đúng người và đúng nơi cho bạn.'
              : 'Điều khoản và chính sách dữ liệu đã có phiên bản mới. Vui lòng xem và đồng ý để tiếp tục.'}
          </p>
        </div>

        {mode === 'profile' && (
          <>
            <label className="block">
              <span className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1.5">Họ tên</span>
              <input
                value={fullName}
                onChange={(e) => setFullName(e.target.value)}
                maxLength={100}
                className="w-full px-3.5 py-3 bg-white border border-[#E5DFD5] rounded-lg text-sm focus:outline-none focus:border-[#4D1F22]"
                placeholder="Tên hiển thị"
              />
            </label>

            <label className="block">
              <span className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1.5">
                <Calendar className="inline w-3.5 h-3.5 mr-1" />
                Ngày sinh (phải đủ 18 tuổi)
              </span>
              <input
                type="date"
                value={birthDate}
                onChange={(e) => setBirthDate(e.target.value)}
                className="w-full px-3.5 py-3 bg-white border border-[#E5DFD5] rounded-lg text-sm focus:outline-none focus:border-[#4D1F22]"
              />
            </label>

            <div>
              <span className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-2">Giới tính</span>
              <div className="flex flex-wrap gap-2">
                {genders.map((g) => (
                  <button type="button" key={g.id} className={chip(genderId === Number(g.id))} onClick={() => setGenderId(Number(g.id))}>
                    {g.name}
                  </button>
                ))}
              </div>
            </div>

            <div>
              <span className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-2">
                <Heart className="inline w-3.5 h-3.5 mr-1" />
                Bạn muốn tìm
              </span>
              <div className="flex flex-wrap gap-2">
                {genders.map((g) => (
                  <button
                    type="button"
                    key={g.id}
                    className={chip(seeking.includes(Number(g.id)))}
                    onClick={() => setSeeking(toggle(seeking, Number(g.id)))}
                  >
                    {g.name}
                  </button>
                ))}
              </div>
            </div>

            {interests.length > 0 && (
              <div>
                <span className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-2">Sở thích (không bắt buộc)</span>
                <div className="flex flex-wrap gap-2">
                  {interests.map((t) => (
                    <button
                      type="button"
                      key={t.id}
                      className={chip(interestIds.includes(Number(t.id)))}
                      onClick={() => setInterestIds(toggle(interestIds, Number(t.id)))}
                    >
                      {t.name}
                    </button>
                  ))}
                </div>
              </div>
            )}
          </>
        )}

        <div className="bg-[#FAF4F2] border border-[#E5D0CB] rounded-xl p-4 text-xs text-[#4D1F22] space-y-2">
          <div className="flex items-center gap-2 font-semibold">
            <ShieldCheck className="w-4 h-4 text-[#B83E4D]" />
            Điều khoản và chính sách dữ liệu {policy?.version ? `(phiên bản ${policy.version})` : ''}
          </div>
          {/* accounts.policy_url (staging: trang #chinh-sach của web); chưa đặt thì mở trang #chinh-sach. */}
          <a
            href={policy?.url || '#chinh-sach'}
            target="_blank"
            rel="noreferrer"
            className="inline-flex items-center gap-1 text-[#B83E4D] hover:underline"
          >
            Đọc toàn văn <ExternalLink className="w-3 h-3" />
          </a>
          <label className="flex items-start gap-2 cursor-pointer select-none">
            <input
              type="checkbox"
              checked={agreed}
              onChange={(e) => setAgreed(e.target.checked)}
              className="mt-0.5 w-3.5 h-3.5 accent-[#B83E4D]"
            />
            <span>Tôi đã đọc và đồng ý điều khoản sử dụng và chính sách dữ liệu của LoveSpot.</span>
          </label>
        </div>

        {error && <p className="text-xs text-[#B83E4D]">{error}</p>}

        <div className="flex items-center justify-between gap-3 pt-1">
          <button type="button" onClick={() => logout()} className="text-xs text-[#7A5E61] hover:text-[#B83E4D] cursor-pointer">
            Đăng xuất
          </button>
          <button
            type="submit"
            disabled={submitting}
            className="bg-[#2B1E1E] hover:bg-[#1D1414] disabled:opacity-60 text-[#FAF7F2] font-semibold text-xs uppercase tracking-[0.14em] py-3 px-6 rounded-lg inline-flex items-center gap-2 cursor-pointer"
          >
            {submitting && <Loader2 className="w-4 h-4 animate-spin" />}
            {mode === 'profile' ? 'Hoàn tất' : 'Đồng ý và tiếp tục'}
          </button>
        </div>
      </form>
    </div>
  );
};
