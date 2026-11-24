import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import { SANCTION, SEVERITY, type SanctionType, type Severity, type ViolationType } from './types'

type Draft = { name: string; severity: Severity; defaultAction: SanctionType }

const EMPTY: Draft = { name: '', severity: 'low', defaultAction: 'warning' }

/** BR-MOD-15: danh mục loại lỗi (tên, mức độ, xử phạt mặc định), chỉ Admin thêm và sửa. Loại lỗi không bị xóa. */
export function ViolationTypesPanel() {
  const queryClient = useQueryClient()
  const [editing, setEditing] = useState<number | 'new' | null>(null)
  const [draft, setDraft] = useState<Draft>(EMPTY)
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)

  const types = useQuery({ queryKey: ['violation-types'], queryFn: () => api<ViolationType[]>('/api/admin/violation-types') })

  const save = useMutation({
    mutationFn: () =>
      editing === 'new'
        ? api<ViolationType>('/api/admin/violation-types', { method: 'POST', body: JSON.stringify({ ...draft, name: draft.name.trim() }) })
        : api<ViolationType>(`/api/admin/violation-types/${editing}`, {
            method: 'PATCH',
            body: JSON.stringify({ ...draft, name: draft.name.trim() }),
          }),
    onSuccess: () => {
      setMessage({ ok: true, text: editing === 'new' ? 'Đã thêm loại lỗi.' : 'Đã lưu loại lỗi.' })
      setEditing(null)
      void queryClient.invalidateQueries({ queryKey: ['violation-types'] })
    },
    onError: (e) => setMessage({ ok: false, text: (e as Error).message }),
  })

  const form = (
    <form
      className="inline-form"
      aria-label="Loại lỗi"
      onSubmit={(e) => {
        e.preventDefault()
        save.mutate()
      }}
    >
      <input aria-label="Tên loại lỗi" value={draft.name} maxLength={100} onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
      <select aria-label="Mức độ" value={draft.severity} onChange={(e) => setDraft({ ...draft, severity: e.target.value as Severity })}>
        {(Object.keys(SEVERITY) as Severity[]).map((s) => (
          <option key={s} value={s}>
            {SEVERITY[s]}
          </option>
        ))}
      </select>
      <select
        aria-label="Xử phạt mặc định"
        value={draft.defaultAction}
        onChange={(e) => setDraft({ ...draft, defaultAction: e.target.value as SanctionType })}
      >
        {(Object.keys(SANCTION) as SanctionType[]).map((s) => (
          <option key={s} value={s}>
            {SANCTION[s]}
          </option>
        ))}
      </select>
      <button type="submit" className="primary" disabled={!draft.name.trim() || save.isPending}>
        Lưu
      </button>
      <button type="button" onClick={() => setEditing(null)}>
        Hủy
      </button>
    </form>
  )

  return (
    <div className="card-inline section-gap">
      <h2>Loại lỗi (chỉ Admin sửa)</h2>
      <p className="muted small">Staff chọn loại lỗi khi xử phạt; mức mặc định được chọn sẵn. Loại lỗi mặc định ban chỉ Admin xử lý.</p>
      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}
      {types.isError && <p className="error">{types.error.message}</p>}
      <table aria-label="Danh mục loại lỗi">
        <thead>
          <tr>
            <th>Tên</th>
            <th>Mức độ</th>
            <th>Xử phạt mặc định</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {types.data?.map((v) =>
            editing === v.id ? (
              <tr key={v.id}>
                <td colSpan={4}>{form}</td>
              </tr>
            ) : (
              <tr key={v.id}>
                <td>{v.name}</td>
                <td>{SEVERITY[v.severity]}</td>
                <td>{SANCTION[v.defaultAction]}</td>
                <td>
                  <button
                    type="button"
                    aria-label={`Sửa loại lỗi ${v.name}`}
                    onClick={() => {
                      setDraft({ name: v.name, severity: v.severity, defaultAction: v.defaultAction })
                      setEditing(v.id)
                      setMessage(null)
                    }}
                  >
                    Sửa
                  </button>
                </td>
              </tr>
            ),
          )}
        </tbody>
      </table>
      {editing === 'new' ? (
        form
      ) : (
        <div>
          <button
            type="button"
            onClick={() => {
              setDraft(EMPTY)
              setEditing('new')
              setMessage(null)
            }}
          >
            Thêm loại lỗi
          </button>
        </div>
      )}
    </div>
  )
}
