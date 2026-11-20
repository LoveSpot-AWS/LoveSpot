import React, { useEffect, useMemo, useState } from 'react';
import {
  ArrowDown, ArrowLeft, ArrowUp, CalendarDays, Heart, Loader2, AlertCircle, Lock, Share2, Sparkles, Trash2, Save, Replace, Plus, RefreshCw
} from 'lucide-react';
import { PlaceMap } from '../places/PlaceMap';
import { PlaceSearch } from './PlaceSearch';
import {
  MAX_PLAN_ITEMS, addPlanItem, deletePlan, deletePlanItem, fromApiTime, getPlan, reorderPlanItems, updatePlan, updatePlanItem,
  type Plan, type PlanItem
} from '../../services/planApi';
import { toRestaurant } from '../../services/mappers';
import { errorText } from '../../services/errorText';
import { useAuth } from '../../contexts/AuthContext';

interface PlanPageProps {
  planId: string;
  onBack: () => void;
  onOpenPlace: (id: string) => void;
}

const BOOKING_STATUS: Record<string, string> = {
  pending: 'Đơn đặt chỗ đang chờ quán xác nhận',
  confirmed: 'Đã đặt chỗ',
  done: 'Đã đến',
  no_show: 'Không đến',
  cancelled: 'Đơn đã hủy',
  rejected: 'Quán đã từ chối'
};

/**
 * Quản lý plan (UC-AI-03): tên, ngày, chia sẻ lên trang cá nhân (BR-AI-16, chỉ người tạo), chặng (giờ, ghi chú, đổi địa điểm, thứ tự,
 * thêm, xóa). Plan chung của Couple: hai người cùng sửa, Couple kết thúc thì chỉ xem (BR-AI-17); canEdit do API quyết.
 * Chặng có đơn đặt chỗ thì không đổi địa điểm, không xóa (BR-BKG-10).
 */
export const PlanPage: React.FC<PlanPageProps> = ({ planId, onBack, onOpenPlace }) => {
  const { user } = useAuth();
  const [plan, setPlan] = useState<Plan | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [title, setTitle] = useState('');
  const [planDate, setPlanDate] = useState('');
  const [adding, setAdding] = useState(false);

  const apply = (p: Plan) => {
    setPlan(p);
    setTitle(p.title);
    setPlanDate(p.planDate ?? '');
  };

  const load = async () => {
    setLoadError(null);
    try {
      apply(await getPlan(planId));
    } catch (err) {
      setLoadError(errorText(err, 'Không tải được plan.'));
    }
  };

  useEffect(() => {
    setPlan(null);
    void load();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [planId]);

  /** Chạy một thao tác; API trả plan mới nhất (kể cả thay đổi của người kia trong Couple). */
  const run = async (work: () => Promise<Plan | void>, fallback: string) => {
    setBusy(true);
    setActionError(null);
    try {
      const next = await work();
      if (next) apply(next);
    } catch (err) {
      setActionError(errorText(err, fallback));
      // Plan có thể đã đổi ở nơi khác (người kia sửa, Couple kết thúc): tải lại để thấy đúng trạng thái.
      await load();
    } finally {
      setBusy(false);
    }
  };

  const places = useMemo(
    () => (plan ? plan.items.map((it) => toRestaurant({ ...it.place, category: it.place.category })) : []),
    [plan]
  );

  if (loadError && !plan) {
    return (
      <div className="pt-28 pb-16 max-w-[900px] mx-auto px-4 sm:px-6">
        <BackButton onBack={onBack} />
        <div role="alert" className="mt-6 p-4 bg-[#FDEEED] border border-[#F4CBC6] rounded-xl text-sm text-[#B83E4D] flex items-center gap-2">
          <AlertCircle className="w-4 h-4 shrink-0" /> {loadError}
        </div>
      </div>
    );
  }

  if (!plan) {
    return (
      <div className="pt-28 pb-16 flex items-center justify-center gap-2 text-sm text-[#7A5E61]">
        <Loader2 className="w-4 h-4 animate-spin" /> Đang tải plan...
      </div>
    );
  }

  const isCreator = user?.id === plan.createdBy.id;
  const isCouple = Boolean(plan.coupleId);
  const canEdit = plan.canEdit;
  const ids = plan.items.map((i) => i.id);
  const titleDirty = title.trim() !== plan.title || planDate !== (plan.planDate ?? '');

  const move = (index: number, delta: number) => {
    const next = [...ids];
    [next[index], next[index + delta]] = [next[index + delta], next[index]];
    void run(() => reorderPlanItems(plan.id, next), 'Không đổi được thứ tự chặng.');
  };

  const remove = async () => {
    if (!window.confirm('Xóa plan này? Không khôi phục được.')) return;
    setBusy(true);
    setActionError(null);
    try {
      await deletePlan(plan.id);
      onBack();
    } catch (err) {
      setActionError(errorText(err, 'Không xóa được plan.'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="pt-24 sm:pt-28 pb-16 max-w-[1100px] mx-auto px-4 sm:px-6">
      <div className="flex items-center justify-between">
        <BackButton onBack={onBack} />
        <button
          type="button"
          onClick={() => run(() => getPlan(plan.id), 'Không tải lại được plan.')}
          disabled={busy}
          className="inline-flex items-center gap-1.5 text-xs text-[#7A5E61] hover:text-[#4D1F22] cursor-pointer"
        >
          <RefreshCw className={`w-3.5 h-3.5 ${busy ? 'animate-spin' : ''}`} /> Tải lại
        </button>
      </div>

      {/* Tiêu đề, nhãn */}
      <header className="mt-4">
        <div className="flex flex-wrap items-center gap-2 text-[11px]">
          {plan.generatedByAi && <Badge icon={Sparkles} text="AI tạo" />}
          {isCouple && <Badge icon={Heart} text="Plan chung của Couple" />}
          {plan.isShared && <Badge icon={Share2} text="Đã chia sẻ" />}
          {!canEdit && <Badge icon={Lock} text="Chỉ xem" />}
        </div>

        {canEdit ? (
          <form
            className="mt-3 flex flex-col sm:flex-row gap-2 sm:items-end"
            onSubmit={(e) => {
              e.preventDefault();
              if (!title.trim()) {
                setActionError('Tên plan không được để trống.');
                return;
              }
              void run(
                () => updatePlan(plan.id, {
                  title: title.trim() !== plan.title ? title.trim() : undefined,
                  planDate: planDate !== (plan.planDate ?? '') ? planDate || null : undefined
                }),
                'Không lưu được tên, ngày của plan.'
              );
            }}
          >
            <label className="flex-1">
              <span className="block text-[11px] uppercase tracking-wider text-[#7A5E61] mb-1">Tên plan</span>
              <input
                value={title}
                maxLength={200}
                onChange={(e) => setTitle(e.target.value)}
                className="w-full px-3 py-2.5 bg-white border border-[#E5DFD5] rounded-lg font-playfair text-xl font-bold text-[#2B1E1E] focus:outline-none focus:border-[#4D1F22]"
              />
            </label>
            <label>
              <span className="block text-[11px] uppercase tracking-wider text-[#7A5E61] mb-1">Ngày hẹn</span>
              <input
                type="date"
                value={planDate}
                onChange={(e) => setPlanDate(e.target.value)}
                className="px-3 py-2.5 bg-white border border-[#E5DFD5] rounded-lg text-sm focus:outline-none focus:border-[#4D1F22]"
              />
            </label>
            <button
              type="submit"
              disabled={!titleDirty || busy}
              className="inline-flex items-center justify-center gap-1.5 px-4 py-2.5 bg-[#2B1E1E] text-white rounded-lg text-xs font-semibold uppercase tracking-wider disabled:opacity-40 cursor-pointer"
            >
              <Save className="w-3.5 h-3.5" /> Lưu
            </button>
          </form>
        ) : (
          <div className="mt-3">
            <h1 className="font-playfair text-2xl sm:text-3xl font-bold text-[#2B1E1E]">{plan.title}</h1>
            {plan.planDate && (
              <p className="text-sm text-[#7A5E61] mt-1 inline-flex items-center gap-1">
                <CalendarDays className="w-4 h-4" /> {new Date(plan.planDate).toLocaleDateString('vi-VN')}
              </p>
            )}
          </div>
        )}

        <p className="text-xs text-[#7A5E61] mt-2">
          Tạo bởi {isCreator ? 'bạn' : plan.createdBy.fullName}
          {isCouple && canEdit && ' · Cả hai người trong Couple cùng sửa được plan này.'}
          {isCouple && !canEdit && ' · Couple đã kết thúc nên plan chung chỉ còn xem.'}
        </p>
      </header>

      {actionError && (
        <div role="alert" className="mt-4 p-3 bg-[#FDEEED] border border-[#F4CBC6] rounded-xl text-xs text-[#B83E4D] flex items-center gap-2">
          <AlertCircle className="w-4 h-4 shrink-0" /> {actionError}
        </div>
      )}

      {/* Chia sẻ: chỉ người tạo bật, tắt (BR-AI-16) */}
      {canEdit && (
        <section aria-label="Chia sẻ" className="mt-5 p-4 bg-[#FFFDFC] border border-[#EBDAD7] rounded-2xl flex flex-col sm:flex-row sm:items-center gap-3">
          <div className="flex-1 text-xs text-[#7A5E61]">
            <p className="text-sm font-semibold text-[#2B1E1E]">Chia sẻ lên trang cá nhân</p>
            <p className="mt-0.5">
              Người đã đăng nhập xem được (chỉ đọc) ở trang cá nhân của người tạo; người đã chặn nhau không thấy. Plan không lên bảng tin.
            </p>
            {!isCreator && <p className="mt-1">Chỉ người tạo plan bật hoặc tắt được.</p>}
          </div>
          <label className={`inline-flex items-center gap-2 text-xs font-semibold ${isCreator ? 'cursor-pointer' : 'opacity-50'}`}>
            <input
              type="checkbox"
              role="switch"
              aria-label="Chia sẻ plan"
              checked={plan.isShared}
              disabled={!isCreator || busy}
              onChange={(e) => run(() => updatePlan(plan.id, { isShared: e.target.checked }), 'Không đổi được chia sẻ.')}
              className="w-4 h-4 accent-[#B83E4D]"
            />
            {plan.isShared ? 'Đang chia sẻ' : 'Không chia sẻ'}
          </label>
        </section>
      )}

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 mt-6">
        {/* Chặng */}
        <section aria-label="Các chặng" className="lg:col-span-7">
          <h2 className="text-xs font-semibold uppercase tracking-wider text-[#4D1F22] mb-3">
            {plan.items.length} chặng{canEdit ? ` (tối đa ${MAX_PLAN_ITEMS})` : ''}
          </h2>
          <ol className="flex flex-col gap-3">
            {plan.items.map((item, index) => (
              <ItemRow
                key={item.id}
                item={item}
                index={index}
                count={plan.items.length}
                canEdit={canEdit}
                busy={busy}
                onOpenPlace={onOpenPlace}
                onMove={move}
                onSave={(patch) => run(() => updatePlanItem(plan.id, item.id, patch), 'Không lưu được chặng.')}
                onDelete={() => run(() => deletePlanItem(plan.id, item.id), 'Không xóa được chặng.')}
              />
            ))}
          </ol>

          {canEdit && plan.items.length < MAX_PLAN_ITEMS && (
            <div className="mt-4">
              {adding ? (
                <div className="p-3 border border-dashed border-[#D9C4C0] rounded-xl">
                  <PlaceSearch
                    label="Thêm chặng"
                    autoFocus
                    disabled={busy}
                    onPick={(p) => {
                      setAdding(false);
                      void run(() => addPlanItem(plan.id, p.id), 'Không thêm được chặng.');
                    }}
                  />
                  <button type="button" onClick={() => setAdding(false)} className="mt-2 text-xs text-[#7A5E61] cursor-pointer">
                    Hủy
                  </button>
                </div>
              ) : (
                <button
                  type="button"
                  onClick={() => setAdding(true)}
                  className="w-full py-3 border border-dashed border-[#D9C4C0] rounded-xl text-xs font-semibold text-[#4D1F22] hover:border-[#B83E4D] inline-flex items-center justify-center gap-1.5 cursor-pointer"
                >
                  <Plus className="w-4 h-4" /> Thêm chặng
                </button>
              )}
            </div>
          )}

          {canEdit && (
            <button
              type="button"
              onClick={remove}
              disabled={busy}
              className="mt-8 inline-flex items-center gap-1.5 text-xs text-[#B83E4D] hover:underline cursor-pointer"
            >
              <Trash2 className="w-3.5 h-3.5" /> Xóa plan
            </button>
          )}
        </section>

        <section aria-label="Bản đồ plan" className="lg:col-span-5">
          <div className="h-72 lg:h-[420px] lg:sticky lg:top-24 rounded-2xl overflow-hidden border border-[#EBDAD7]">
            <PlaceMap key={plan.items.map((i) => i.place.id).join(',')} places={places} onSelect={onOpenPlace} />
          </div>
        </section>
      </div>
    </div>
  );
};

interface ItemRowProps {
  item: PlanItem;
  index: number;
  count: number;
  canEdit: boolean;
  busy: boolean;
  onOpenPlace: (id: string) => void;
  onMove: (index: number, delta: number) => void;
  onSave: (patch: { startTime?: string; note?: string; placeId?: string }) => void;
  onDelete: () => void;
}

const ItemRow: React.FC<ItemRowProps> = ({ item, index, count, canEdit, busy, onOpenPlace, onMove, onSave, onDelete }) => {
  const [time, setTime] = useState(fromApiTime(item.startTime));
  const [note, setNote] = useState(item.note ?? '');
  const [changing, setChanging] = useState(false);

  useEffect(() => {
    setTime(fromApiTime(item.startTime));
    setNote(item.note ?? '');
  }, [item.startTime, item.note]);

  const dirty = time !== fromApiTime(item.startTime) || note.trim() !== (item.note ?? '');
  const booking = item.booking;
  // Đơn đang hiệu lực (BR-BKG-10): không đổi địa điểm, không xóa chặng.
  const locked = Boolean(booking && booking.status !== 'cancelled' && booking.status !== 'rejected');
  const label = `Chặng ${index + 1}: ${item.place.name}`;

  return (
    <li aria-label={label} className="p-4 bg-white border border-[#EBDAD7] rounded-xl">
      <div className="flex items-start gap-3">
        <span className="w-7 h-7 rounded-full bg-[#4D1F22] text-white text-xs font-bold flex items-center justify-center shrink-0">
          {index + 1}
        </span>
        <div className="min-w-0 flex-1">
          <button type="button" onClick={() => onOpenPlace(item.place.id)} className="text-left text-sm font-bold text-[#2B1E1E] hover:text-[#B83E4D] cursor-pointer">
            {item.place.name}
          </button>
          <p className="text-[11px] text-[#7A5E61] truncate">
            {item.place.category} · {item.place.address}
          </p>
          {booking && <p className="text-[11px] mt-1 text-[#8A5A00]">{BOOKING_STATUS[booking.status] ?? 'Có đơn đặt chỗ'}</p>}
        </div>
        {canEdit && (
          <div className="flex items-center gap-1 shrink-0">
            <IconButton label={`Đưa lên: ${item.place.name}`} icon={ArrowUp} disabled={busy || index === 0} onClick={() => onMove(index, -1)} />
            <IconButton label={`Đưa xuống: ${item.place.name}`} icon={ArrowDown} disabled={busy || index === count - 1} onClick={() => onMove(index, 1)} />
            <IconButton
              label={`Xóa chặng: ${item.place.name}`}
              icon={Trash2}
              disabled={busy || locked || count <= 1}
              title={locked ? 'Chặng có đơn đặt chỗ' : count <= 1 ? 'Plan cần ít nhất một chặng' : undefined}
              onClick={onDelete}
            />
          </div>
        )}
      </div>

      {canEdit ? (
        <div className="mt-3 grid grid-cols-1 sm:grid-cols-[120px_1fr_auto] gap-2 sm:items-start">
          <label className="text-[11px] text-[#7A5E61]">
            Giờ
            <input
              type="time"
              aria-label={`Giờ: ${item.place.name}`}
              value={time}
              onChange={(e) => setTime(e.target.value)}
              className="mt-0.5 w-full px-2 py-2 bg-white border border-[#E5DFD5] rounded-lg text-sm text-[#2B1E1E] focus:outline-none focus:border-[#4D1F22]"
            />
          </label>
          <label className="text-[11px] text-[#7A5E61]">
            Ghi chú
            <textarea
              aria-label={`Ghi chú: ${item.place.name}`}
              rows={1}
              maxLength={500}
              value={note}
              onChange={(e) => setNote(e.target.value)}
              className="mt-0.5 w-full px-2 py-2 bg-white border border-[#E5DFD5] rounded-lg text-sm text-[#2B1E1E] focus:outline-none focus:border-[#4D1F22]"
            />
          </label>
          <div className="flex sm:flex-col gap-1.5 sm:pt-4">
            <button
              type="button"
              disabled={!dirty || busy}
              onClick={() => onSave({ startTime: time, note })}
              className="px-3 py-2 bg-[#2B1E1E] text-white rounded-lg text-[11px] font-semibold uppercase tracking-wider disabled:opacity-40 cursor-pointer"
            >
              Lưu chặng
            </button>
            <button
              type="button"
              disabled={busy || locked}
              title={locked ? 'Chặng có đơn đặt chỗ' : undefined}
              onClick={() => setChanging((v) => !v)}
              className="px-3 py-2 border border-[#E5DFD5] rounded-lg text-[11px] font-semibold text-[#4D1F22] inline-flex items-center gap-1 disabled:opacity-40 cursor-pointer"
            >
              <Replace className="w-3 h-3" /> Đổi quán
            </button>
          </div>
          {changing && (
            <div className="sm:col-span-3">
              <PlaceSearch
                label={`Đổi quán: ${item.place.name}`}
                autoFocus
                disabled={busy}
                onPick={(p) => {
                  setChanging(false);
                  onSave({ placeId: p.id });
                }}
              />
            </div>
          )}
        </div>
      ) : (
        (item.startTime || item.note) && (
          <p className="mt-2 text-xs text-[#4D1F22]">
            {item.startTime && <span className="font-semibold">{fromApiTime(item.startTime)}</span>}
            {item.startTime && item.note && ' · '}
            {item.note}
          </p>
        )
      )}
    </li>
  );
};

const IconButton: React.FC<{
  label: string;
  icon: React.ComponentType<{ className?: string }>;
  disabled?: boolean;
  title?: string;
  onClick: () => void;
}> = ({ label, icon: Icon, disabled, title, onClick }) => (
  <button
    type="button"
    aria-label={label}
    title={title ?? label}
    disabled={disabled}
    onClick={onClick}
    className="p-1.5 rounded-lg border border-[#EBDAD7] text-[#7A5E61] hover:text-[#B83E4D] hover:border-[#B83E4D] disabled:opacity-30 disabled:hover:text-[#7A5E61] disabled:hover:border-[#EBDAD7] cursor-pointer"
  >
    <Icon className="w-3.5 h-3.5" />
  </button>
);

const Badge: React.FC<{ icon: React.ComponentType<{ className?: string }>; text: string }> = ({ icon: Icon, text }) => (
  <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full bg-[#FDEEED] border border-[#F4CBC6] text-[#B83E4D] font-semibold">
    <Icon className="w-3 h-3" /> {text}
  </span>
);

const BackButton: React.FC<{ onBack: () => void }> = ({ onBack }) => (
  <button type="button" onClick={onBack} className="inline-flex items-center gap-1.5 text-xs text-[#7A5E61] hover:text-[#4D1F22] cursor-pointer">
    <ArrowLeft className="w-3.5 h-3.5" /> Danh sách plan
  </button>
);
