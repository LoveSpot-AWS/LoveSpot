import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import { formatTime } from '../moderation/types'
import {
  ACTION,
  ACTOR_TYPE,
  CHOICE,
  CONFLICT_KIND,
  showJson,
  type AuditLogDetail,
  type Resolution,
  type RestorePlan,
} from './types'

/** Bảng so sánh dữ liệu trước và sau; cột có đổi được tô nổi. */
function DiffTable({ log }: { log: AuditLogDetail }) {
  const columns = Array.from(new Set([...Object.keys(log.oldData ?? {}), ...Object.keys(log.newData ?? {})]))
  const changed = new Set(log.changedColumns)
  return (
    <table aria-label="So sánh dữ liệu trước và sau">
      <thead>
        <tr>
          <th>Cột</th>
          <th>Trước</th>
          <th>Sau</th>
        </tr>
      </thead>
      <tbody>
        {columns.map((c) => (
          <tr key={c} className={changed.has(c) ? 'changed' : ''} data-testid={changed.has(c) ? 'diff-changed' : 'diff-row'}>
            <td>
              <code>{c}</code>
            </td>
            <td className="clip">{log.oldData ? showJson(log.oldData[c]) : '—'}</td>
            <td className="clip">{log.newData ? showJson(log.newData[c]) : '—'}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

/**
 * UC-ADM-03 chi tiết dòng nhật ký (dữ liệu trước, sau). UC-ADM-04 khôi phục: xem trước bản so sánh, xử lý từng xung đột, nhập lý
 * do, rồi chạy trọn vẹn hoặc hủy toàn bộ (BR-ADM-06). Bảng và cột không khôi phục được theo BR-ADM-07, BR-ADM-11, BR-ADM-16 do
 * API quyết định. Lần khôi phục cũng được ghi nhật ký.
 */
export function AuditDetailPanel({ logId, onBack, onFilterActor }: { logId: number; onBack: () => void; onFilterActor: (id: string) => void }) {
  const queryClient = useQueryClient()
  const [plan, setPlan] = useState<RestorePlan | null>(null)
  const [choices, setChoices] = useState<Record<string, Resolution>>({})
  const [reason, setReason] = useState('')
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)

  const log = useQuery({ queryKey: ['audit-log', logId], queryFn: () => api<AuditLogDetail>(`/api/admin/audit-logs/${logId}`) })
  const resolutions = () => Object.values(choices)

  const preview = useMutation({
    mutationFn: () =>
      api<RestorePlan>(`/api/admin/audit-logs/${logId}/restore/preview`, {
        method: 'POST',
        body: JSON.stringify({ resolutions: resolutions() }),
      }),
    onSuccess: (p) => {
      setPlan(p)
      setMessage(null)
    },
    onError: (e) => setMessage({ ok: false, text: (e as Error).message }),
  })

  const restore = useMutation({
    mutationFn: () =>
      api<{ restored: { table: string; recordId: string; columns: string[] }[] }>(`/api/admin/audit-logs/${logId}/restore`, {
        method: 'POST',
        body: JSON.stringify({ reason: reason.trim(), planVersion: plan!.planVersion, resolutions: resolutions() }),
      }),
    onSuccess: (r) => {
      setMessage({ ok: true, text: `Đã khôi phục ${r.restored.length} bản ghi. Lần khôi phục được ghi vào nhật ký.` })
      setPlan(null)
      setChoices({})
      setReason('')
      void queryClient.invalidateQueries({ queryKey: ['audit-logs'] })
    },
    onError: (e) => setMessage({ ok: false, text: `${(e as Error).message} Hãy xem trước lại.` }),
  })

  function choose(conflictId: string, choice: string, value?: unknown) {
    setChoices({ ...choices, [conflictId]: { conflictId, choice, ...(value !== undefined ? { value } : {}) } })
    setPlan((p) => (p ? { ...p, canExecute: false } : p))
  }

  if (log.isPending) return <p>Đang tải…</p>
  if (log.isError) return <p className="error">{log.error.message}</p>
  const l = log.data

  return (
    <section>
      <button type="button" onClick={onBack}>
        ← Nhật ký
      </button>
      <h1>
        Nhật ký #{l.id}: {ACTION[l.action]} {l.table}
      </h1>
      <div className="card-inline">
        <dl>
          <dt>Bản ghi</dt>
          <dd>
            <code>{l.recordId ?? '—'}</code>
          </dd>
          <dt>Người thực hiện</dt>
          <dd>
            {ACTOR_TYPE[l.actorType] ?? l.actorType}
            {l.actorId && (
              <>
                {' · '}
                <button type="button" className="link" onClick={() => onFilterActor(l.actorId!)}>
                  {l.actorName ?? l.actorId}
                </button>
              </>
            )}
          </dd>
          <dt>Thời điểm</dt>
          <dd>{formatTime(l.createdAt)}</dd>
          {l.reason && (
            <>
              <dt>Lý do</dt>
              <dd>{l.reason}</dd>
            </>
          )}
          {l.restoredFromLogId && (
            <>
              <dt>Khôi phục từ</dt>
              <dd>Nhật ký #{l.restoredFromLogId}</dd>
            </>
          )}
        </dl>
      </div>

      <DiffTable log={l} />

      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}

      <div className="card-inline section-gap">
        <h2>Khôi phục</h2>
        {!l.restorable ? (
          <p className="muted" data-testid="not-restorable">
            Không khôi phục được: {l.notRestorableReason}
          </p>
        ) : (
          <>
            <p className="muted small">
              Đưa dữ liệu về như trước thay đổi này. Xem trước bản so sánh, xử lý từng xung đột, nhập lý do; chạy trọn vẹn hoặc không
              chạy gì (BR-ADM-06).
            </p>
            <div className="actions">
              <button type="button" disabled={preview.isPending} onClick={() => preview.mutate()}>
                {plan ? 'Xem trước lại' : 'Xem trước khôi phục'}
              </button>
            </div>
          </>
        )}

        {plan && (
          <div data-testid="restore-plan">
            {plan.steps.map((s) => (
              <div key={`${s.table}/${s.recordId}`} className="restore-step">
                <h3>
                  {s.operation === 'insert' ? 'Thêm lại' : 'Ghi lại'} {s.table} <code>{s.recordId}</code>
                </h3>
                {s.changes.length > 0 ? (
                  <table aria-label={`Thay đổi ${s.table}`}>
                    <thead>
                      <tr>
                        <th>Cột</th>
                        <th>Hiện tại</th>
                        <th>Sau khi khôi phục</th>
                      </tr>
                    </thead>
                    <tbody>
                      {s.changes.map((c) => (
                        <tr key={c.column} data-testid="restore-change">
                          <td>
                            <code>{c.column}</code>
                          </td>
                          <td className="clip">{showJson(c.current)}</td>
                          <td className="clip">{showJson(c.target)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                ) : (
                  <p className="muted small">Không có cột nào cần ghi lại.</p>
                )}
                {s.notRestored.length > 0 && (
                  <p className="muted small">Không khôi phục (giữ hiện tại, BR-ADM-07, BR-ADM-16): {s.notRestored.join(', ')}</p>
                )}
                {s.warnings.map((w) => (
                  <p key={w} className="muted small">
                    {w}
                  </p>
                ))}
              </div>
            ))}

            {plan.conflicts.length > 0 && (
              <div className="conflicts">
                <h3>Xung đột cần xử lý ({plan.conflicts.length})</h3>
                {plan.conflicts.map((c) => (
                  <fieldset key={c.id} className="conflict" data-testid="restore-conflict">
                    <legend>
                      {CONFLICT_KIND[c.kind]} · {c.table}
                      {c.column ? `.${c.column}` : ''}
                    </legend>
                    <p>{c.message}</p>
                    <p className="muted small">
                      Hiện tại: <code>{showJson(c.current)}</code> · Trong nhật ký: <code>{showJson(c.target)}</code>
                    </p>
                    {c.options.length === 0 ? (
                      <p className="error small">Không gỡ được xung đột này; chỉ có thể hủy khôi phục.</p>
                    ) : (
                      c.options.map((o) => (
                        <label key={o} className="check">
                          <input
                            type="radio"
                            name={`conflict-${c.id}`}
                            checked={choices[c.id]?.choice === o}
                            onChange={() => choose(c.id, o, o === 'set_value' ? (c.current ?? null) : undefined)}
                          />
                          {CHOICE[o] ?? o}
                        </label>
                      ))
                    )}
                    {choices[c.id]?.choice === 'set_value' && (
                      <label className="field">
                        Giá trị (JSON{c.kind === 'unique' ? ', dạng {"cột": giá trị}' : ''})
                        <input
                          defaultValue={JSON.stringify(choices[c.id].value ?? null)}
                          onChange={(e) => {
                            try {
                              choose(c.id, 'set_value', JSON.parse(e.target.value))
                            } catch {
                              choose(c.id, 'set_value', e.target.value)
                            }
                          }}
                        />
                      </label>
                    )}
                  </fieldset>
                ))}
                <p className="muted small">Đổi lựa chọn thì bấm "Xem trước lại" để kiểm lại trước khi khôi phục.</p>
              </div>
            )}

            <label className="field">
              Lý do khôi phục (bắt buộc, ghi vào nhật ký)
              <textarea value={reason} onChange={(e) => setReason(e.target.value)} maxLength={1000} rows={2} />
            </label>
            <div className="actions">
              <button
                type="button"
                className="primary"
                disabled={!plan.canExecute || !reason.trim() || restore.isPending}
                title={!plan.canExecute ? 'Còn xung đột chưa xử lý, chưa xem trước lại, hoặc không có thay đổi nào' : undefined}
                onClick={() => restore.mutate()}
              >
                Khôi phục
              </button>
              <button
                type="button"
                onClick={() => {
                  setPlan(null)
                  setChoices({})
                }}
              >
                Hủy
              </button>
            </div>
          </div>
        )}
      </div>
    </section>
  )
}
