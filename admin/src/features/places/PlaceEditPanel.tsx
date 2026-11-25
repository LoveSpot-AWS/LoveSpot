import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import { mapLink, PLACE_STATUS, SOURCE, type AdminPlace, type Named } from './types'

type Draft = {
  name: string
  address: string
  lat: string
  lng: string
  categoryId: number
  priceMin: string
  priceMax: string
  phone: string
  openHours: string
  tagIds: number[]
}

function toDraft(p: AdminPlace): Draft {
  return {
    name: p.name,
    address: p.address,
    lat: String(p.lat),
    lng: String(p.lng),
    categoryId: p.categoryId,
    priceMin: p.priceMin === null ? '' : String(p.priceMin),
    priceMax: p.priceMax === null ? '' : String(p.priceMax),
    phone: p.phone ?? '',
    openHours: p.openHours ? JSON.stringify(p.openHours, null, 2) : '',
    tagIds: p.tags.map((t) => t.id),
  }
}

const num = (s: string) => (s.trim() === '' ? null : Number(s))

/**
 * BR-PLC-15: Staff, Admin sửa mọi thông tin địa điểm (tên, địa chỉ, tọa độ, danh mục, giá, giờ mở cửa, số điện thoại, tag).
 * BR-PLC-16: ẩn địa điểm bắt buộc lý do, Shop của quán nhận thông báo kèm lý do; quán đang ẩn không nhận đơn mới, đơn đang mở vẫn
 * giữ. Quán chờ duyệt, bị từ chối đi qua luồng duyệt đề xuất (UC-PLC-05), không đổi trạng thái ở đây. Lần sửa được ghi nhật ký.
 */
export function PlaceEditPanel({ placeId, onBack, backLabel }: { placeId: string; onBack: () => void; backLabel: string }) {
  const queryClient = useQueryClient()
  const [draft, setDraft] = useState<Draft | null>(null)
  const [hideReason, setHideReason] = useState('')
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)

  const place = useQuery({ queryKey: ['admin-place', placeId], queryFn: () => api<AdminPlace>(`/api/admin/places/${placeId}`) })
  const categories = useQuery({ queryKey: ['categories'], queryFn: () => api<Named[]>('/api/categories'), staleTime: 300_000 })
  const tags = useQuery({ queryKey: ['place-tags'], queryFn: () => api<Named[]>('/api/place-tags'), staleTime: 300_000 })

  const p = place.data
  const d = draft ?? (p ? toDraft(p) : null)
  const set = (patch: Partial<Draft>) => d && setDraft({ ...d, ...patch })

  let hoursError: string | null = null
  let hours: unknown = null
  if (d && d.openHours.trim() !== '') {
    try {
      hours = JSON.parse(d.openHours)
      if (typeof hours !== 'object' || hours === null || Array.isArray(hours)) hoursError = 'Giờ mở cửa phải là một JSON object.'
    } catch {
      hoursError = 'Giờ mở cửa không phải JSON hợp lệ.'
    }
  }

  const done = (text: string) => (updated: AdminPlace) => {
    queryClient.setQueryData(['admin-place', placeId], updated)
    void queryClient.invalidateQueries({ queryKey: ['admin-places'] })
    void queryClient.invalidateQueries({ queryKey: ['admin-proposals'] })
    setDraft(null)
    setHideReason('')
    setMessage({ ok: true, text })
  }
  const fail = (e: unknown) => setMessage({ ok: false, text: (e as Error).message })

  const save = useMutation({
    mutationFn: () =>
      api<AdminPlace>(`/api/admin/places/${placeId}`, {
        method: 'PATCH',
        body: JSON.stringify({
          name: d!.name.trim(),
          address: d!.address.trim(),
          lat: Number(d!.lat),
          lng: Number(d!.lng),
          categoryId: d!.categoryId,
          priceMin: num(d!.priceMin),
          priceMax: num(d!.priceMax),
          phone: d!.phone.trim(),
          openHours: d!.openHours.trim() === '' ? null : hours,
          tagIds: d!.tagIds,
        }),
      }),
    onSuccess: done('Đã lưu thông tin địa điểm.'),
    onError: fail,
  })

  const visibility = useMutation({
    mutationFn: (hide: boolean) =>
      api<AdminPlace>(`/api/admin/places/${placeId}`, {
        method: 'PATCH',
        body: JSON.stringify(hide ? { status: 'hidden', hiddenReason: hideReason.trim() } : { status: 'active' }),
      }),
    onSuccess: (updated) =>
      done(updated.status === 'hidden' ? 'Đã ẩn địa điểm. Shop của quán (nếu có) nhận thông báo kèm lý do.' : 'Đã hiện lại địa điểm.')(updated),
    onError: fail,
  })

  if (place.isPending) return <p>Đang tải…</p>
  if (place.isError) return <p className="error">{place.error.message}</p>
  if (!p || !d) return null

  const changed = draft !== null
  const valid = d.name.trim() && d.address.trim() && d.lat.trim() && d.lng.trim() && !hoursError

  return (
    <section>
      <button type="button" onClick={onBack}>
        ← {backLabel}
      </button>
      <h1>Sửa địa điểm: {p.name}</h1>
      <p className="muted">
        {PLACE_STATUS[p.status]} · {SOURCE[p.source]}
        {p.shop ? ` · Shop: ${p.shop.businessName}` : ' · Chưa có Shop'} ·{' '}
        <a href={mapLink(p.lat, p.lng)} target="_blank" rel="noreferrer">
          Xem vị trí trên bản đồ
        </a>
      </p>
      {p.statusReason && (
        <p className="notice" data-testid="status-reason">
          Lý do {p.status === 'hidden' ? 'ẩn' : 'từ chối'}: {p.statusReason}
        </p>
      )}
      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}

      <form
        className="card-inline"
        aria-label="Thông tin địa điểm"
        onSubmit={(e) => {
          e.preventDefault()
          save.mutate()
        }}
      >
        <div className="grid-2">
          <label className="field">
            Tên quán
            <input value={d.name} maxLength={200} onChange={(e) => set({ name: e.target.value })} />
          </label>
          <label className="field">
            Địa chỉ
            <input value={d.address} maxLength={500} onChange={(e) => set({ address: e.target.value })} />
          </label>
          <label className="field">
            Vĩ độ
            <input type="number" step="any" value={d.lat} onChange={(e) => set({ lat: e.target.value })} />
          </label>
          <label className="field">
            Kinh độ
            <input type="number" step="any" value={d.lng} onChange={(e) => set({ lng: e.target.value })} />
          </label>
          <label className="field">
            Danh mục
            <select value={d.categoryId} onChange={(e) => set({ categoryId: Number(e.target.value) })}>
              {categories.data?.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </select>
          </label>
          <label className="field">
            Số điện thoại (để trống là xóa)
            <input value={d.phone} maxLength={20} onChange={(e) => set({ phone: e.target.value })} />
          </label>
          <label className="field">
            Giá thấp nhất (đồng)
            <input type="number" min={0} value={d.priceMin} onChange={(e) => set({ priceMin: e.target.value })} />
          </label>
          <label className="field">
            Giá cao nhất (đồng)
            <input type="number" min={0} value={d.priceMax} onChange={(e) => set({ priceMax: e.target.value })} />
          </label>
        </div>
        <label className="field">
          Giờ mở cửa (JSON object, ví dụ {'{"mon-sun": "07:00-22:00"}'}; để trống là xóa)
          <textarea value={d.openHours} rows={3} onChange={(e) => set({ openHours: e.target.value })} />
        </label>
        {hoursError && (
          <p className="error small" role="alert">
            {hoursError}
          </p>
        )}
        <fieldset className="choice">
          <legend>Tag</legend>
          {tags.data?.map((t) => (
            <label key={t.id} className="check">
              <input
                type="checkbox"
                checked={d.tagIds.includes(t.id)}
                onChange={(e) => set({ tagIds: e.target.checked ? [...d.tagIds, t.id] : d.tagIds.filter((x) => x !== t.id) })}
              />
              {t.name}
            </label>
          ))}
        </fieldset>
        <div className="actions">
          <button type="submit" className="primary" disabled={!changed || !valid || save.isPending}>
            Lưu thông tin
          </button>
          <button type="button" disabled={!changed} onClick={() => setDraft(null)}>
            Hoàn tác
          </button>
        </div>
      </form>

      {(p.status === 'active' || p.status === 'hidden') && (
        <form
          className="card-inline"
          aria-label={p.status === 'active' ? 'Ẩn địa điểm' : 'Hiện lại địa điểm'}
          onSubmit={(e) => {
            e.preventDefault()
            visibility.mutate(p.status === 'active')
          }}
        >
          <h2>{p.status === 'active' ? 'Ẩn địa điểm' : 'Hiện lại địa điểm'}</h2>
          {p.status === 'active' ? (
            <>
              <p className="muted small">
                Quán bị ẩn khỏi trang người dùng và không nhận đơn mới; đơn đang mở vẫn giữ. Shop nhận thông báo kèm lý do để sửa thông
                tin (BR-PLC-16).
              </p>
              <label className="field">
                Lý do ẩn (bắt buộc)
                <textarea value={hideReason} maxLength={1000} rows={2} onChange={(e) => setHideReason(e.target.value)} />
              </label>
              <div className="actions">
                <button type="submit" className="danger" disabled={!hideReason.trim() || visibility.isPending}>
                  Ẩn địa điểm
                </button>
              </div>
            </>
          ) : (
            <div className="actions">
              <button type="submit" className="primary" disabled={visibility.isPending}>
                Hiện lại địa điểm
              </button>
            </div>
          )}
        </form>
      )}
    </section>
  )
}
