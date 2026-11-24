import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import { formatTime } from '../moderation/types'

/** GET /api/admin/settings: tham số vận hành (BR-ADM-12) kèm lần sửa gần nhất. */
export type Setting = {
  key: string
  value: unknown
  description: string | null
  updatedBy: string | null
  updatedAt: string
  updatedByName: string | null
  lastReason: string | null
  editable: boolean
  constraint: string | null
}

export const SALES_ENABLED = 'billing.sales_enabled'

/** Giá trị nhập ở ô sửa (chuỗi) đổi về đúng kiểu JSON của tham số; API vẫn kiểm miền giá trị. */
function parseValue(current: unknown, text: string): unknown {
  if (typeof current === 'number') return text.trim() === '' ? NaN : Number(text)
  if (typeof current === 'boolean') return text === 'true'
  return text
}

function show(value: unknown): string {
  if (typeof value === 'boolean') return value ? 'true' : 'false'
  return typeof value === 'string' ? value : JSON.stringify(value)
}

/**
 * BR-ADM-12, BR-ADM-15: Admin chỉnh tham số vận hành, không cần triển khai lại; mỗi lần sửa bắt buộc lý do, ghi nhật ký. Hiện
 * miền giá trị và lần sửa gần nhất (ai sửa, lúc nào, lý do).
 */
export function SettingsPanel() {
  const queryClient = useQueryClient()
  const [editing, setEditing] = useState<Setting | null>(null)
  const [text, setText] = useState('')
  const [reason, setReason] = useState('')
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)

  const settings = useQuery({ queryKey: ['admin-settings'], queryFn: () => api<Setting[]>('/api/admin/settings') })

  const save = useMutation({
    mutationFn: (s: Setting) =>
      api<Setting>(`/api/admin/settings/${encodeURIComponent(s.key)}`, {
        method: 'PUT',
        body: JSON.stringify({ value: parseValue(s.value, text), reason: reason.trim() }),
      }),
    onSuccess: (s) => {
      setMessage({ ok: true, text: `Đã lưu ${s.key}.` })
      setEditing(null)
      void queryClient.invalidateQueries({ queryKey: ['admin-settings'] })
    },
    onError: (e) => setMessage({ ok: false, text: (e as Error).message }),
  })

  return (
    <div className="card-inline section-gap">
      <h2>Tham số vận hành</h2>
      <p className="muted small">Mỗi lần sửa bắt buộc nhập lý do và được ghi nhật ký (BR-ADM-15). Giá trị áp dụng ngay.</p>
      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}
      {settings.isPending && <p>Đang tải…</p>}
      {settings.isError && <p className="error">{settings.error.message}</p>}
      {settings.data && (
        <table aria-label="Tham số vận hành">
          <thead>
            <tr>
              <th>Tham số</th>
              <th>Giá trị</th>
              <th>Sửa gần nhất</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {settings.data.map((s) =>
              editing?.key === s.key ? (
                <tr key={s.key}>
                  <td colSpan={4}>
                    <form
                      className="setting-form"
                      aria-label={`Sửa ${s.key}`}
                      onSubmit={(e) => {
                        e.preventDefault()
                        save.mutate(s)
                      }}
                    >
                      <strong>{s.key}</strong>
                      <span className="muted small">{s.description}</span>
                      <label className="field">
                        Giá trị mới ({s.constraint})
                        {typeof s.value === 'boolean' ? (
                          <select value={text} onChange={(e) => setText(e.target.value)}>
                            <option value="true">true</option>
                            <option value="false">false</option>
                          </select>
                        ) : (
                          <input
                            type={typeof s.value === 'number' ? 'number' : 'text'}
                            value={text}
                            onChange={(e) => setText(e.target.value)}
                          />
                        )}
                      </label>
                      <label className="field">
                        Lý do (bắt buộc)
                        <textarea value={reason} onChange={(e) => setReason(e.target.value)} maxLength={1000} rows={2} />
                      </label>
                      <div className="actions">
                        <button type="submit" className="primary" disabled={!reason.trim() || save.isPending}>
                          Lưu
                        </button>
                        <button type="button" onClick={() => setEditing(null)}>
                          Hủy
                        </button>
                      </div>
                    </form>
                  </td>
                </tr>
              ) : (
                <tr key={s.key} data-testid="setting-row">
                  <td>
                    <code>{s.key}</code>
                    {s.description && <div className="muted small">{s.description}</div>}
                    {s.constraint && <div className="muted small">Miền giá trị: {s.constraint}</div>}
                  </td>
                  <td>
                    <strong>{show(s.value)}</strong>
                  </td>
                  <td>
                    {formatTime(s.updatedAt)}
                    <div className="muted small">{s.updatedByName ?? 'Hệ thống (khởi tạo)'}</div>
                    {s.lastReason && <div className="muted small">Lý do: {s.lastReason}</div>}
                  </td>
                  <td>
                    {s.editable ? (
                      <button
                        type="button"
                        aria-label={`Sửa ${s.key}`}
                        onClick={() => {
                          setEditing(s)
                          setText(show(s.value))
                          setReason('')
                          setMessage(null)
                        }}
                      >
                        Sửa
                      </button>
                    ) : (
                      <span className="muted small">Không chỉnh ở đây</span>
                    )}
                  </td>
                </tr>
              ),
            )}
          </tbody>
        </table>
      )}
    </div>
  )
}
