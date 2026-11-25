import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import { SALES_ENABLED, SettingsPanel, type Setting } from './SettingsPanel'

/** GET /api/admin/packages. aiQuota vẫn trả về nhưng không hiện (BR-AI-10 tạm không áp dụng). */
type Package = {
  id: number
  name: string
  price: number
  durationDays: number | null
  aiQuota: number
  isActive: boolean
  isFree: boolean
  purchasable: boolean
}

type Draft = { name: string; price: string; durationDays: string; reason: string }

const EMPTY: Draft = { name: '', price: '0', durationDays: '', reason: '' }

const money = new Intl.NumberFormat('vi-VN')

/**
 * UC-AI-06 Gói và tham số (chỉ Admin). Gói: tạo, sửa, ngừng bán, bán lại, mọi thao tác đều bắt buộc lý do và được ghi nhật
 * ký (BR-ADM-15); gói không bị xóa (BR-AI-07). Ô số lượt AI bị ẩn khi BR-AI-10 tạm không áp dụng; dữ liệu vẫn giữ. Hiện rõ khi đang không bán gói (BR-AI-18).
 */
export function PackagesPage() {
  const queryClient = useQueryClient()
  const [editing, setEditing] = useState<number | 'new' | null>(null)
  const [draft, setDraft] = useState<Draft>(EMPTY)
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)
  const [toggling, setToggling] = useState<Package | null>(null)
  const [toggleReason, setToggleReason] = useState('')

  const packages = useQuery({ queryKey: ['admin-packages'], queryFn: () => api<Package[]>('/api/admin/packages') })
  const settings = useQuery({ queryKey: ['admin-settings'], queryFn: () => api<Setting[]>('/api/admin/settings') })
  const salesEnabled = settings.data?.find((s) => s.key === SALES_ENABLED)?.value

  const done = (text: string) => () => {
    setMessage({ ok: true, text })
    setEditing(null)
    void queryClient.invalidateQueries({ queryKey: ['admin-packages'] })
  }
  const fail = (e: unknown) => setMessage({ ok: false, text: (e as Error).message })

  const save = useMutation({
    mutationFn: () => {
      const body = {
        name: draft.name.trim(),
        price: Number(draft.price),
        durationDays: draft.durationDays.trim() === '' ? null : Number(draft.durationDays),
      }
      return editing === 'new'
        ? // BR-AI-10 tạm không áp dụng: gói mới không có số lượt AI (ô bị ẩn), cột vẫn giữ.
          api<Package>('/api/admin/packages', {
            method: 'POST',
            body: JSON.stringify({ ...body, aiQuota: 0, reason: draft.reason.trim() }),
          })
        : api<Package>(`/api/admin/packages/${editing}`, {
            method: 'PATCH',
            body: JSON.stringify({ ...body, reason: draft.reason.trim() }),
          })
    },
    onSuccess: done(editing === 'new' ? 'Đã tạo gói.' : 'Đã lưu gói.'),
    onError: fail,
  })

  const toggle = useMutation({
    mutationFn: (p: Package) =>
      api<Package>(`/api/admin/packages/${p.id}/${p.isActive ? 'deactivate' : 'activate'}`, {
        method: 'POST',
        body: JSON.stringify({ reason: toggleReason.trim() }),
      }),
    onSuccess: (p) => {
      setToggling(null)
      setToggleReason('')
      done(p.isActive ? `Đã bán lại gói ${p.name}.` : `Đã ngừng bán gói ${p.name}.`)()
    },
    onError: fail,
  })

  const isNew = editing === 'new'
  const form = (
    <form
      className="setting-form"
      aria-label={isNew ? 'Tạo gói' : 'Sửa gói'}
      onSubmit={(e) => {
        e.preventDefault()
        save.mutate()
      }}
    >
      <div className="inline-form">
        <label className="field">
          Tên gói
          <input value={draft.name} maxLength={100} onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
        </label>
        <label className="field">
          Giá (đồng; 0 là miễn phí)
          <input type="number" min={0} value={draft.price} onChange={(e) => setDraft({ ...draft, price: e.target.value })} />
        </label>
        <label className="field">
          Thời hạn (ngày; trống là không hết hạn)
          <input
            type="number"
            min={1}
            value={draft.durationDays}
            onChange={(e) => setDraft({ ...draft, durationDays: e.target.value })}
          />
        </label>
      </div>
      <label className="field">
        {isNew ? 'Lý do tạo gói' : 'Lý do sửa'} (bắt buộc, ghi nhật ký)
        <textarea value={draft.reason} onChange={(e) => setDraft({ ...draft, reason: e.target.value })} maxLength={1000} rows={2} />
      </label>
      <div className="actions">
        <button type="submit" className="primary" disabled={!draft.name.trim() || !draft.reason.trim() || save.isPending}>
          {isNew ? 'Tạo gói' : 'Lưu'}
        </button>
        <button type="button" onClick={() => setEditing(null)}>
          Hủy
        </button>
      </div>
    </form>
  )

  return (
    <section>
      <h1>Gói và tham số</h1>

      {salesEnabled === false && (
        <p className="notice" role="note" data-testid="sales-disabled">
          <strong>Đang không bán gói</strong> (BR-AI-18): người dùng không mua được gói nào, mọi Member dùng gói Free và không giới hạn
          lượt AI. Bật lại bằng tham số <code>{SALES_ENABLED}</code> ở phần Tham số vận hành.
        </p>
      )}
      {salesEnabled === true && <p className="muted">Đang bán gói: người dùng mua được các gói đang bán có giá lớn hơn 0.</p>}

      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}
      {packages.isPending && <p>Đang tải…</p>}
      {packages.isError && <p className="error">{packages.error.message}</p>}
      {packages.data && (
        <table aria-label="Danh sách gói">
          <thead>
            <tr>
              <th>Tên gói</th>
              <th>Giá</th>
              <th>Thời hạn</th>
              <th>Trạng thái</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {packages.data.map((p) =>
              editing === p.id ? (
                <tr key={p.id}>
                  <td colSpan={5}>{form}</td>
                </tr>
              ) : (
                <tr key={p.id} data-testid="package-row">
                  <td>
                    {p.name} {p.isFree && <span className="badge">Gói Free</span>}
                  </td>
                  <td>{p.price === 0 ? 'Miễn phí' : `${money.format(p.price)} đ`}</td>
                  <td>{p.durationDays ? `${p.durationDays} ngày` : 'Không hết hạn'}</td>
                  <td>{p.isActive ? 'Đang bán' : <span className="badge danger">Ngừng bán</span>}</td>
                  <td>
                    <span className="actions">
                      <button
                        type="button"
                        aria-label={`Sửa gói ${p.name}`}
                        onClick={() => {
                          setDraft({ name: p.name, price: String(p.price), durationDays: p.durationDays ? String(p.durationDays) : '', reason: '' })
                          setEditing(p.id)
                          setMessage(null)
                        }}
                      >
                        Sửa
                      </button>
                      <button
                        type="button"
                        className={p.isActive ? 'danger' : ''}
                        aria-label={`${p.isActive ? 'Ngừng bán' : 'Bán lại'} gói ${p.name}`}
                        disabled={toggle.isPending || (p.isFree && p.isActive)}
                        title={p.isFree && p.isActive ? 'Gói Free gán cho người dùng mới, không ngừng bán được (BR-AI-03)' : undefined}
                        onClick={() => {
                          setToggling(p)
                          setToggleReason('')
                          setMessage(null)
                        }}
                      >
                        {p.isActive ? 'Ngừng bán' : 'Bán lại'}
                      </button>
                    </span>
                  </td>
                </tr>
              ),
            )}
          </tbody>
        </table>
      )}
      {toggling && (
        <form
          className="card-inline"
          aria-label={toggling.isActive ? 'Ngừng bán gói' : 'Bán lại gói'}
          onSubmit={(e) => {
            e.preventDefault()
            toggle.mutate(toggling)
          }}
        >
          <h2>
            {toggling.isActive ? 'Ngừng bán' : 'Bán lại'} gói {toggling.name}
          </h2>
          {toggling.isActive && <p className="muted small">Gói không bị xóa và bán lại được (BR-AI-07).</p>}
          <label className="field">
            Lý do (bắt buộc, ghi nhật ký)
            <textarea value={toggleReason} onChange={(e) => setToggleReason(e.target.value)} maxLength={1000} rows={2} />
          </label>
          <div className="actions">
            <button type="submit" className={toggling.isActive ? 'danger' : 'primary'} disabled={!toggleReason.trim() || toggle.isPending}>
              Xác nhận {toggling.isActive ? 'ngừng bán' : 'bán lại'}
            </button>
            <button type="button" onClick={() => setToggling(null)}>
              Hủy
            </button>
          </div>
        </form>
      )}
      {isNew ? (
        <div className="card-inline">{form}</div>
      ) : (
        <div className="actions section-top">
          <button
            type="button"
            onClick={() => {
              setDraft(EMPTY)
              setEditing('new')
              setMessage(null)
            }}
          >
            Tạo gói mới
          </button>
        </div>
      )}

      <SettingsPanel />
    </section>
  )
}
