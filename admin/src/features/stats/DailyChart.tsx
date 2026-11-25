import { useState, type KeyboardEvent, type PointerEvent } from 'react'

export type DailyPoint = { day: string; value: number }

const W = 720
const H = 220
const PAD = { top: 16, right: 16, bottom: 28, left: 48 }

const dayLabel = (d: string) => `${d.slice(8, 10)}/${d.slice(5, 7)}`

/** Mốc trục tung dễ đọc: 0 rồi bước tròn (1, 2, 5 × 10^n). */
function ticks(max: number): number[] {
  if (max <= 0) return [0]
  const raw = max / 4
  const pow = 10 ** Math.floor(Math.log10(raw))
  const step = [1, 2, 5, 10].map((m) => m * pow).find((s) => s >= raw) ?? raw
  const out: number[] = []
  for (let v = 0; v <= max + step / 2; v += step) out.push(v)
  return out
}

/**
 * Biểu đồ đường một chuỗi theo ngày (một màu, không cần chú thích: tiêu đề nêu chỉ số). Đường dóng bám ngày gần con trỏ, tooltip
 * hiện ngày và giá trị; dùng phím trái, phải khi đang chọn biểu đồ. Bảng số liệu luôn có ở dưới để đọc không cần rê chuột.
 */
export function DailyChart({ points, label, format }: { points: DailyPoint[]; label: string; format: (v: number) => string }) {
  const [active, setActive] = useState<number | null>(null)
  if (points.length === 0) return <p className="muted">Không có số liệu.</p>

  const max = Math.max(...points.map((p) => p.value))
  const yTicks = ticks(max)
  const top = yTicks[yTicks.length - 1] || 1
  const innerW = W - PAD.left - PAD.right
  const innerH = H - PAD.top - PAD.bottom
  const x = (i: number) => PAD.left + (points.length === 1 ? innerW / 2 : (i / (points.length - 1)) * innerW)
  const y = (v: number) => PAD.top + innerH - (v / top) * innerH
  const path = points.map((p, i) => `${i === 0 ? 'M' : 'L'}${x(i).toFixed(1)},${y(p.value).toFixed(1)}`).join(' ')
  const every = Math.max(1, Math.ceil(points.length / 8))

  function onMove(e: PointerEvent<SVGSVGElement>) {
    const box = e.currentTarget.getBoundingClientRect()
    const px = ((e.clientX - box.left) / box.width) * W
    const i = Math.round(((px - PAD.left) / innerW) * (points.length - 1))
    setActive(Math.min(points.length - 1, Math.max(0, i)))
  }

  function onKey(e: KeyboardEvent<SVGSVGElement>) {
    if (e.key === 'ArrowRight') setActive((a) => Math.min(points.length - 1, (a ?? -1) + 1))
    if (e.key === 'ArrowLeft') setActive((a) => Math.max(0, (a ?? points.length) - 1))
  }

  const p = active === null ? null : points[active]
  return (
    <figure className="chart">
      <div className="chart-box">
        <svg
          viewBox={`0 0 ${W} ${H}`}
          role="img"
          aria-label={`${label} theo ngày`}
          tabIndex={0}
          onPointerMove={onMove}
          onPointerLeave={() => setActive(null)}
          onKeyDown={onKey}
          onBlur={() => setActive(null)}
        >
          {yTicks.map((t) => (
            <g key={t}>
              <line className="grid" x1={PAD.left} x2={W - PAD.right} y1={y(t)} y2={y(t)} />
              <text className="axis" x={PAD.left - 8} y={y(t) + 4} textAnchor="end">
                {format(t)}
              </text>
            </g>
          ))}
          {points.map((pt, i) =>
            i % every === 0 ? (
              <text key={pt.day} className="axis" x={x(i)} y={H - 8} textAnchor="middle">
                {dayLabel(pt.day)}
              </text>
            ) : null,
          )}
          <path className="series" d={path} />
          {p && active !== null && (
            <g>
              <line className="crosshair" x1={x(active)} x2={x(active)} y1={PAD.top} y2={PAD.top + innerH} />
              <circle className="marker" cx={x(active)} cy={y(p.value)} r={4} />
            </g>
          )}
        </svg>
        {p && active !== null && (
          <div
            className="tooltip"
            role="status"
            style={{ left: `${(x(active) / W) * 100}%`, transform: active > points.length / 2 ? 'translateX(-105%)' : 'translateX(5%)' }}
          >
            <strong>{format(p.value)}</strong>
            <span className="muted small">{dayLabel(p.day)}/{p.day.slice(0, 4)}</span>
          </div>
        )}
      </div>
      <details>
        <summary>Bảng số liệu</summary>
        <table aria-label={`Bảng ${label}`}>
          <thead>
            <tr>
              <th>Ngày</th>
              <th>{label}</th>
            </tr>
          </thead>
          <tbody>
            {points.map((pt) => (
              <tr key={pt.day}>
                <td>{dayLabel(pt.day)}/{pt.day.slice(0, 4)}</td>
                <td>{format(pt.value)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </details>
    </figure>
  )
}
