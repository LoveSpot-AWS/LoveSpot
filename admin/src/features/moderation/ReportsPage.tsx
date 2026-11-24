import { useState, type ChangeEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { api, type PageResult } from '../../api/client'
import { useSession } from '../../auth/session'
import { ReportDetailPanel } from './ReportDetailPanel'
import { ViolationTypesPanel } from './ViolationTypesPanel'
import { formatTime, REPORT_STATUS, TARGET, type AdminReport, type TargetType } from './types'

/**
 * UC-MOD-02..05: hàng đợi báo cáo (cũ trước), gồm cả cờ hệ thống tự gắn (BR-MOD-14). Bấm một báo cáo để xem và xử lý.
 * Admin quản lý thêm danh mục loại lỗi (BR-MOD-15).
 */
export function ReportsPage() {
  const { me } = useSession()
  const isAdmin = me?.role === 'admin'
  const [status, setStatus] = useState('open')
  const [source, setSource] = useState('')
  const [targetType, setTargetType] = useState('')
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<string | null>(null)

  const reports = useQuery({
    queryKey: ['admin-reports', status, source, targetType, page],
    queryFn: () =>
      api<PageResult<AdminReport>>(
        `/api/admin/reports?${new URLSearchParams({
          status,
          ...(source ? { source } : {}),
          ...(targetType ? { targetType } : {}),
          page: String(page),
          pageSize: '20',
        })}`,
      ),
  })

  if (selected) {
    return <ReportDetailPanel reportId={selected} isAdmin={isAdmin} onBack={() => setSelected(null)} />
  }

  const filter = (set: (v: string) => void) => (e: ChangeEvent<HTMLSelectElement>) => {
    set(e.target.value)
    setPage(1)
  }

  return (
    <section>
      <h1>Báo cáo, xử phạt</h1>
      <div className="filters">
        <label>
          Trạng thái
          <select aria-label="Trạng thái" value={status} onChange={filter(setStatus)}>
            <option value="open">Chờ xử lý</option>
            <option value="resolved">Đã xử lý</option>
            <option value="rejected">Đã bác</option>
            <option value="all">Tất cả</option>
          </select>
        </label>
        <label>
          Nguồn
          <select aria-label="Nguồn" value={source} onChange={filter(setSource)}>
            <option value="">Tất cả</option>
            <option value="user">Người dùng báo cáo</option>
            <option value="system">Hệ thống gắn cờ</option>
          </select>
        </label>
        <label>
          Đối tượng
          <select aria-label="Đối tượng" value={targetType} onChange={filter(setTargetType)}>
            <option value="">Tất cả</option>
            {(Object.keys(TARGET) as TargetType[]).map((t) => (
              <option key={t} value={t}>
                {TARGET[t]}
              </option>
            ))}
          </select>
        </label>
        <button type="button" className="refresh" onClick={() => void reports.refetch()} disabled={reports.isFetching}>
          {reports.isFetching ? 'Đang tải…' : 'Tải lại'}
        </button>
      </div>

      {reports.isPending && <p>Đang tải…</p>}
      {reports.isError && <p className="error">{reports.error.message}</p>}
      {reports.data && (
        <>
          <table aria-label="Danh sách báo cáo">
            <thead>
              <tr>
                <th>Thời điểm</th>
                <th>Nguồn</th>
                <th>Đối tượng</th>
                <th>Lý do</th>
                <th>Trạng thái</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {reports.data.items.map((r) => (
                <tr key={r.id} data-testid="report-row">
                  <td>{formatTime(r.createdAt)}</td>
                  <td>
                    {r.source === 'system' ? (
                      <span className="badge">Hệ thống</span>
                    ) : (
                      (r.reporter?.fullName ?? <span className="muted">Đã xóa tài khoản</span>)
                    )}
                  </td>
                  <td>{TARGET[r.targetType]}</td>
                  <td className="clip">{r.reason}</td>
                  <td>{REPORT_STATUS[r.status]}</td>
                  <td>
                    <button type="button" onClick={() => setSelected(r.id)} aria-label={`${r.status === 'open' ? 'Xử lý' : 'Xem'} báo cáo: ${r.reason}`}>
                      {r.status === 'open' ? 'Xử lý' : 'Xem'}
                    </button>
                  </td>
                </tr>
              ))}
              {reports.data.items.length === 0 && (
                <tr>
                  <td colSpan={6} className="muted">
                    Không có báo cáo nào.
                  </td>
                </tr>
              )}
            </tbody>
          </table>
          <div className="pager">
            <button type="button" disabled={page === 1} onClick={() => setPage(page - 1)}>
              Trang trước
            </button>
            <span>Trang {page}</span>
            <button type="button" disabled={!reports.data.hasMore} onClick={() => setPage(page + 1)}>
              Trang sau
            </button>
          </div>
        </>
      )}

      {isAdmin && <ViolationTypesPanel />}
    </section>
  )
}
