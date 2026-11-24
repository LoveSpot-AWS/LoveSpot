import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'
import { ACCOUNT_STATUS, REPORT_STATUS, TARGET_STATE } from '../moderation/types'
import { DailyChart, type DailyPoint } from './DailyChart'

type Count = { key: string; count: number }

/** GET /api/admin/stats/overview (BR-ADM-14). */
type Overview = {
  from: string
  to: string
  newUsers: Count[]
  newCouples: number
  newPosts: number
  bookings: Count[]
  reports: Count[]
  revenue: { gross: number; refunded: number; net: number }
  activeSubscriptions: Count[]
  aiRequests: number
  aiSuccess: number
  aiFallback: number
  aiFallbackByReason: Count[]
  aiFailed: number
}

type Series = { metric: string; from: string; to: string; points: DailyPoint[] }

const number = new Intl.NumberFormat('vi-VN')
const money = (v: number) => `${number.format(v)} đ`

const METRICS: Record<string, { label: string; format: (v: number) => string }> = {
  new_users: { label: 'Người dùng mới', format: (v) => number.format(v) },
  new_couples: { label: 'Couple mới', format: (v) => number.format(v) },
  new_posts: { label: 'Bài mới', format: (v) => number.format(v) },
  bookings: { label: 'Đơn đặt chỗ', format: (v) => number.format(v) },
  reports: { label: 'Báo cáo', format: (v) => number.format(v) },
  revenue: { label: 'Doanh thu gói', format: money },
  ai_success: { label: 'Gọi AI thành công', format: (v) => number.format(v) },
  ai_fallback: { label: 'Gợi ý dự phòng', format: (v) => number.format(v) },
}

const ROLE: Record<string, string> = { member: 'Member', shop: 'Shop', staff: 'Staff', admin: 'Admin' }

/** Lý do dự phòng của AI_service (docs/ai-prompt-contract.md). */
const FALLBACK_REASON: Record<string, string> = {
  llm_rate_limited: 'Mô hình quá tải (429)',
  llm_timeout: 'Quá thời gian',
  llm_http_error: 'Lỗi HTTP của mô hình',
  llm_unavailable: 'Chưa có mô hình ngôn ngữ',
  llm_invalid_json: 'Kết quả không phải JSON hợp lệ',
  llm_invalid_plan: 'Kết quả không hợp lệ',
  llm_truncated: 'Kết quả bị cắt (max_tokens)',
  unknown: 'Không rõ lý do',
}

/** Ngày hôm nay theo giờ Việt Nam (yyyy-MM-dd). */
function vnToday(offsetDays = 0): string {
  const d = new Date(Date.now() + 7 * 3600_000 + offsetDays * 86_400_000)
  return d.toISOString().slice(0, 10)
}

const total = (rows: Count[]) => rows.reduce((s, r) => s + r.count, 0)

function Breakdown({ rows, label }: { rows: Count[]; label: (key: string) => string }) {
  if (rows.length === 0) return <p className="muted small">Không có.</p>
  return (
    <ul className="breakdown">
      {rows.map((r) => (
        <li key={r.key}>
          <span>{label(r.key)}</span>
          <strong>{number.format(r.count)}</strong>
        </li>
      ))}
    </ul>
  )
}

/**
 * UC-ADM-02, BR-ADM-14: người dùng mới theo vai trò và trạng thái; Couple mới; bài mới; đơn đặt chỗ theo trạng thái; báo cáo;
 * doanh thu gói (thanh toán thành công trừ hoàn tiền); số gói đang hiệu lực theo gói; số lần gọi AI thành công và số lần trả gợi
 * ý dự phòng (kèm lý do). Lọc theo khoảng ngày (giờ Việt Nam, tối đa 366 ngày); biểu đồ theo ngày cho từng chỉ số.
 */
export function StatsPage() {
  const [from, setFrom] = useState(vnToday(-29))
  const [to, setTo] = useState(vnToday())
  const [metric, setMetric] = useState('new_users')
  const range = new URLSearchParams({ from, to })

  const overview = useQuery({
    queryKey: ['admin-stats', from, to],
    queryFn: () => api<Overview>(`/api/admin/stats/overview?${range}`),
  })
  const series = useQuery({
    queryKey: ['admin-stats-series', metric, from, to],
    queryFn: () => api<Series>(`/api/admin/stats/series?${new URLSearchParams({ metric, from, to })}`),
  })

  const o = overview.data
  return (
    <section>
      <h1>Thống kê</h1>
      <div className="filters">
        <label>
          Từ ngày
          <input type="date" aria-label="Từ ngày" value={from} max={to} onChange={(e) => setFrom(e.target.value)} />
        </label>
        <label>
          Đến ngày
          <input type="date" aria-label="Đến ngày" value={to} min={from} onChange={(e) => setTo(e.target.value)} />
        </label>
        <span className="muted small refresh">Ngày theo giờ Việt Nam, tối đa 366 ngày.</span>
      </div>

      {overview.isPending && <p>Đang tải…</p>}
      {overview.isError && <p className="error">{overview.error.message}</p>}
      {o && (
        <div className="stat-grid" data-testid="stats-overview">
          <div className="stat">
            <span className="muted small">Người dùng mới</span>
            <strong data-testid="stat-new-users">{number.format(total(o.newUsers))}</strong>
            <Breakdown
              rows={o.newUsers}
              label={(k) => {
                const [role, status] = k.split('/')
                return `${ROLE[role] ?? role} · ${ACCOUNT_STATUS[status] ?? status}`
              }}
            />
          </div>
          <div className="stat">
            <span className="muted small">Couple mới</span>
            <strong>{number.format(o.newCouples)}</strong>
          </div>
          <div className="stat">
            <span className="muted small">Bài mới</span>
            <strong>{number.format(o.newPosts)}</strong>
          </div>
          <div className="stat">
            <span className="muted small">Đơn đặt chỗ</span>
            <strong>{number.format(total(o.bookings))}</strong>
            <Breakdown rows={o.bookings} label={(k) => TARGET_STATE[k] ?? k} />
          </div>
          <div className="stat">
            <span className="muted small">Báo cáo</span>
            <strong>{number.format(total(o.reports))}</strong>
            <Breakdown
              rows={o.reports}
              label={(k) => {
                const [source, status] = k.split('/')
                return `${source === 'system' ? 'Hệ thống' : 'Người dùng'} · ${REPORT_STATUS[status as keyof typeof REPORT_STATUS] ?? status}`
              }}
            />
          </div>
          <div className="stat">
            <span className="muted small">Doanh thu gói (thực thu)</span>
            <strong>{money(o.revenue.net)}</strong>
            <ul className="breakdown">
              <li>
                <span>Thanh toán thành công</span>
                <strong>{money(o.revenue.gross)}</strong>
              </li>
              <li>
                <span>Đã hoàn tiền</span>
                <strong>{money(o.revenue.refunded)}</strong>
              </li>
            </ul>
          </div>
          <div className="stat">
            <span className="muted small">Gói đang hiệu lực (lúc xem)</span>
            <strong>{number.format(total(o.activeSubscriptions))}</strong>
            <Breakdown rows={o.activeSubscriptions} label={(k) => k} />
          </div>
          <div className="stat stat-wide">
            <span className="muted small">Gọi AI</span>
            <div className="stat-row">
              <div>
                <strong data-testid="stat-ai-success">{number.format(o.aiSuccess)}</strong>
                <span className="muted small">thành công</span>
              </div>
              <div>
                <strong data-testid="stat-ai-fallback">{number.format(o.aiFallback)}</strong>
                <span className="muted small">gợi ý dự phòng</span>
              </div>
              <div>
                <strong>{number.format(o.aiFailed)}</strong>
                <span className="muted small">lỗi (báo người dùng thử lại)</span>
              </div>
            </div>
            <span className="muted small">Dự phòng theo lý do</span>
            <Breakdown rows={o.aiFallbackByReason} label={(k) => `${FALLBACK_REASON[k] ?? k} (${k})`} />
          </div>
        </div>
      )}

      <div className="card-inline section-gap">
        <div className="chart-head">
          <h2>{METRICS[metric].label} theo ngày</h2>
          <label className="filters">
            <span className="sr-only">Chỉ số</span>
            <select aria-label="Chỉ số" value={metric} onChange={(e) => setMetric(e.target.value)}>
              {Object.entries(METRICS).map(([k, m]) => (
                <option key={k} value={k}>
                  {m.label}
                </option>
              ))}
            </select>
          </label>
        </div>
        {series.isPending && <p>Đang tải…</p>}
        {series.isError && <p className="error">{series.error.message}</p>}
        {series.data && <DailyChart points={series.data.points} label={METRICS[metric].label} format={METRICS[metric].format} />}
      </div>
    </section>
  )
}
