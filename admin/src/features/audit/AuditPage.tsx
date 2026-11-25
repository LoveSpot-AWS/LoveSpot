import { useState } from 'react'
import { useInfiniteQuery, useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'
import { formatTime } from '../moderation/types'
import { AuditDetailPanel } from './AuditDetailPanel'
import { ACTION, ACTOR_TYPE, type AuditLog, type AuditTable } from './types'

type Page = { items: AuditLog[]; nextCursor: string | null }

/** yyyy-MM-dd giờ Việt Nam → mốc UTC đầu ngày (00:00 giờ Việt Nam là 17:00 hôm trước theo UTC). */
const vnStartUtc = (day: string, addDays = 0) => new Date(Date.parse(`${day}T00:00:00+07:00`) + addDays * 86_400_000).toISOString()

/**
 * UC-ADM-03 Xem nhật ký (chỉ Admin, BR-ADM-05): mới nhất trước; lọc theo bảng, bản ghi, người thực hiện, thao tác, khoảng ngày
 * (giờ Việt Nam). Nhật ký chỉ ghi thêm, không ai sửa hay xóa (BR-ADM-04). Bấm một dòng để xem trước, sau và khôi phục (UC-ADM-04).
 */
export function AuditPage() {
  const [table, setTable] = useState('')
  const [recordId, setRecordId] = useState('')
  const [action, setAction] = useState('')
  const [actorType, setActorType] = useState('')
  const [actorId, setActorId] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [selected, setSelected] = useState<number | null>(null)

  const tables = useQuery({ queryKey: ['audit-tables'], queryFn: () => api<AuditTable[]>('/api/admin/audit-logs/tables') })
  const filters = {
    ...(table ? { table } : {}),
    ...(recordId.trim() ? { recordId: recordId.trim() } : {}),
    ...(action ? { action } : {}),
    ...(actorType ? { actorType } : {}),
    ...(actorId.trim() ? { actorId: actorId.trim() } : {}),
    ...(from ? { from: vnStartUtc(from) } : {}),
    ...(to ? { to: vnStartUtc(to, 1) } : {}),
  }
  const logs = useInfiniteQuery({
    queryKey: ['audit-logs', filters],
    initialPageParam: null as string | null,
    queryFn: ({ pageParam }) =>
      api<Page>(`/api/admin/audit-logs?${new URLSearchParams({ ...filters, pageSize: '30', ...(pageParam ? { cursor: pageParam } : {}) })}`),
    getNextPageParam: (last) => last.nextCursor,
  })

  if (selected !== null) {
    return (
      <AuditDetailPanel
        logId={selected}
        onBack={() => setSelected(null)}
        onFilterActor={(id) => {
          setActorId(id)
          setSelected(null)
        }}
      />
    )
  }

  const rows = logs.data?.pages.flatMap((p) => p.items) ?? []
  return (
    <section>
      <h1>Nhật ký và khôi phục</h1>
      <div className="filters">
        <label>
          Bảng
          <select aria-label="Bảng" value={table} onChange={(e) => setTable(e.target.value)}>
            <option value="">Tất cả</option>
            {tables.data?.map((t) => (
              <option key={t.table} value={t.table}>
                {t.table}
                {t.restorable ? '' : ' (không khôi phục)'}
              </option>
            ))}
          </select>
        </label>
        <label>
          Bản ghi
          <input aria-label="Bản ghi" placeholder="Khóa bản ghi" value={recordId} onChange={(e) => setRecordId(e.target.value)} />
        </label>
        <label>
          Thao tác
          <select aria-label="Thao tác" value={action} onChange={(e) => setAction(e.target.value)}>
            <option value="">Tất cả</option>
            {Object.entries(ACTION).map(([k, v]) => (
              <option key={k} value={k}>
                {v}
              </option>
            ))}
          </select>
        </label>
        <label>
          Loại người thực hiện
          <select aria-label="Loại người thực hiện" value={actorType} onChange={(e) => setActorType(e.target.value)}>
            <option value="">Tất cả</option>
            {Object.entries(ACTOR_TYPE).map(([k, v]) => (
              <option key={k} value={k}>
                {v}
              </option>
            ))}
          </select>
        </label>
        <label>
          Mã người thực hiện
          <input aria-label="Mã người thực hiện" placeholder="Bấm tên trong danh sách để lọc" value={actorId} onChange={(e) => setActorId(e.target.value)} />
        </label>
        <label>
          Từ ngày
          <input type="date" aria-label="Từ ngày" value={from} onChange={(e) => setFrom(e.target.value)} />
        </label>
        <label>
          Đến ngày
          <input type="date" aria-label="Đến ngày" value={to} onChange={(e) => setTo(e.target.value)} />
        </label>
        <button type="button" className="refresh" onClick={() => void logs.refetch()} disabled={logs.isFetching}>
          {logs.isFetching ? 'Đang tải…' : 'Tải lại'}
        </button>
      </div>

      {logs.isPending && <p>Đang tải…</p>}
      {logs.isError && <p className="error">{logs.error.message}</p>}
      {logs.data && (
        <>
          <table aria-label="Danh sách nhật ký">
            <thead>
              <tr>
                <th>Thời điểm</th>
                <th>Bảng, bản ghi</th>
                <th>Thao tác</th>
                <th>Cột đổi</th>
                <th>Người thực hiện</th>
                <th>Lý do</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.id} data-testid="audit-row">
                  <td>{formatTime(r.createdAt)}</td>
                  <td>
                    {r.table}
                    <div className="muted small clip">
                      <code>{r.recordId ?? '—'}</code>
                    </div>
                  </td>
                  <td>{ACTION[r.action]}</td>
                  <td className="clip small">{r.changedColumns.join(', ') || '—'}</td>
                  <td>
                    {ACTOR_TYPE[r.actorType] ?? r.actorType}
                    {r.actorId && (
                      <div>
                        <button type="button" className="link small" onClick={() => setActorId(r.actorId!)} title="Lọc theo người này">
                          {r.actorName ?? r.actorId}
                        </button>
                      </div>
                    )}
                  </td>
                  <td className="clip small">{r.reason ?? ''}</td>
                  <td>
                    <button type="button" aria-label={`Xem nhật ký #${r.id}`} onClick={() => setSelected(r.id)}>
                      Xem
                    </button>
                  </td>
                </tr>
              ))}
              {rows.length === 0 && (
                <tr>
                  <td colSpan={7} className="muted">
                    Không có dòng nhật ký nào.
                  </td>
                </tr>
              )}
            </tbody>
          </table>
          <div className="pager">
            <button type="button" disabled={!logs.hasNextPage || logs.isFetchingNextPage} onClick={() => void logs.fetchNextPage()}>
              {logs.isFetchingNextPage ? 'Đang tải…' : 'Tải thêm'}
            </button>
            <span>{rows.length} dòng</span>
          </div>
        </>
      )}
    </section>
  )
}
