import { useRef, useState, type DragEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, ApiError } from '../../api/client'

type PlaceImage = { id: string; url: string; sortOrder: number; createdAt: string }
type Upload = { key: string; uploadUrl: string; contentType: string; expiresAt: string }

// BR-PLC-24: cùng quy tắc với API (API vẫn kiểm lại).
const MAX_IMAGES = 10
const MAX_BYTES = 5 * 1024 * 1024
const TYPES = ['image/jpeg', 'image/png', 'image/webp']

/** Lỗi của từng file khi chọn, trước khi gửi; null là hợp lệ. */
export function fileProblem(file: File): string | null {
  if (!TYPES.includes(file.type)) return `${file.name}: chỉ nhận JPG, PNG hoặc WebP.`
  if (file.size > MAX_BYTES) return `${file.name}: quá 5 MB.`
  if (file.size === 0) return `${file.name}: file rỗng.`
  return null
}

/**
 * UC-PLC-10: xem, tải nhiều ảnh, kéo để sắp xếp (ảnh đầu là ảnh đại diện), xóa ảnh của một quán. Mỗi ảnh: xin link presigned PUT,
 * PUT file thẳng lên kho ảnh (không qua API), rồi xác nhận. Phải tick ô xác nhận quyền sử dụng ảnh mới tải được.
 */
export function PlaceImagesPanel({ place, onBack }: { place: { id: string; name: string }; onBack: () => void }) {
  const base = `/api/admin/places/${place.id}/images`
  const queryClient = useQueryClient()
  const fileInput = useRef<HTMLInputElement>(null)
  const [rights, setRights] = useState(false)
  const [messages, setMessages] = useState<string[]>([])
  const [progress, setProgress] = useState<string | null>(null)
  const [order, setOrder] = useState<PlaceImage[] | null>(null)
  const [dragId, setDragId] = useState<string | null>(null)

  const images = useQuery({ queryKey: ['place-images', place.id], queryFn: () => api<PlaceImage[]>(base) })
  const shown = order ?? images.data ?? []
  const set = (list: PlaceImage[]) => {
    queryClient.setQueryData(['place-images', place.id], list)
    void queryClient.invalidateQueries({ queryKey: ['admin-places'] })
  }

  async function uploadOne(file: File): Promise<PlaceImage[]> {
    const upload = await api<Upload>(`${base}/uploads`, {
      method: 'POST',
      body: JSON.stringify({ contentType: file.type, size: file.size, rightsConfirmed: rights }),
    })
    // PUT thẳng lên kho ảnh: không gửi token Lovespot, Content-Type phải đúng loại đã ký.
    const put = await fetch(upload.uploadUrl, { method: 'PUT', headers: { 'Content-Type': upload.contentType }, body: file })
    if (!put.ok) throw new Error(`${file.name}: tải lên kho ảnh không thành công (${put.status}).`)
    return api<PlaceImage[]>(base, {
      method: 'POST',
      body: JSON.stringify({ key: upload.key, size: file.size, rightsConfirmed: rights }),
    })
  }

  async function onFiles(files: FileList | null) {
    if (!files || files.length === 0) return
    const list = Array.from(files)
    const problems = list.map(fileProblem).filter((p): p is string => p !== null)
    const room = MAX_IMAGES - shown.length
    if (list.length > room) problems.push(`Mỗi quán tối đa ${MAX_IMAGES} ảnh; còn thêm được ${Math.max(room, 0)} ảnh.`)
    if (problems.length > 0) {
      setMessages(problems)
      return
    }

    setMessages([])
    const errors: string[] = []
    for (const [i, file] of list.entries()) {
      setProgress(`Đang tải ${i + 1}/${list.length}: ${file.name}`)
      try {
        set(await uploadOne(file))
      } catch (e) {
        errors.push(e instanceof ApiError ? `${file.name}: ${e.message}` : (e as Error).message)
      }
    }
    setProgress(null)
    setMessages(errors.length > 0 ? errors : [`Đã thêm ${list.length} ảnh.`])
    if (fileInput.current) fileInput.current.value = ''
  }

  const saveOrder = useMutation({
    mutationFn: (ids: string[]) => api<PlaceImage[]>(`${base}/order`, { method: 'PUT', body: JSON.stringify({ imageIds: ids }) }),
    onSuccess: (list) => {
      set(list)
      setOrder(null)
      setMessages(['Đã lưu thứ tự ảnh.'])
    },
    onError: (e) => setMessages([(e as Error).message]),
  })

  const remove = useMutation({
    mutationFn: (id: string) => api<PlaceImage[]>(`${base}/${id}`, { method: 'DELETE' }),
    onSuccess: (list) => {
      set(list)
      setOrder(null)
      setMessages(['Đã xóa ảnh.'])
    },
    onError: (e) => setMessages([(e as Error).message]),
  })

  function move(from: number, to: number) {
    if (to < 0 || to >= shown.length || from === to) return
    const next = [...shown]
    const [item] = next.splice(from, 1)
    next.splice(to, 0, item)
    setOrder(next)
  }

  function onDrop(event: DragEvent, targetIndex: number) {
    event.preventDefault()
    const from = shown.findIndex((i) => i.id === dragId)
    if (from >= 0) move(from, targetIndex)
    setDragId(null)
  }

  return (
    <section>
      <button type="button" onClick={onBack}>
        ← Danh sách quán
      </button>
      <h1>Ảnh quán: {place.name}</h1>
      <p className="muted">
        Tối đa {MAX_IMAGES} ảnh, JPG/PNG/WebP, mỗi ảnh tối đa 5 MB. Ảnh đầu tiên là ảnh đại diện. Không dùng ảnh lấy từ Foody,
        Google Maps hay nguồn có bản quyền khác.
      </p>

      <div className="upload card-inline">
        <label className="check">
          <input type="checkbox" checked={rights} onChange={(e) => setRights(e.target.checked)} />
          Tôi xác nhận ảnh do tôi chụp hoặc tôi có quyền sử dụng ảnh này cho Lovespot.
        </label>
        <label className={`file ${!rights || progress !== null ? 'disabled' : ''}`}>
          Chọn ảnh để tải lên
          <input
            ref={fileInput}
            type="file"
            accept={TYPES.join(',')}
            multiple
            disabled={!rights || progress !== null || shown.length >= MAX_IMAGES}
            onChange={(e) => void onFiles(e.target.files)}
          />
        </label>
        {progress && <p role="status">{progress}</p>}
        {messages.map((m) => (
          <p key={m} className={m.startsWith('Đã ') ? 'ok' : 'error'} role={m.startsWith('Đã ') ? 'status' : 'alert'}>
            {m}
          </p>
        ))}
      </div>

      {images.isPending && <p>Đang tải…</p>}
      {images.isError && <p className="error">{images.error.message}</p>}
      {images.data && shown.length === 0 && <p className="muted">Quán chưa có ảnh thật (web đang hiện ảnh minh họa theo danh mục).</p>}

      <ol className="image-grid" aria-label="Ảnh của quán">
        {shown.map((image, index) => (
          <li
            key={image.id}
            draggable
            onDragStart={() => setDragId(image.id)}
            onDragOver={(e) => e.preventDefault()}
            onDrop={(e) => onDrop(e, index)}
            className={dragId === image.id ? 'dragging' : ''}
            data-testid="place-image"
          >
            <img src={image.url} alt={`Ảnh ${index + 1} của ${place.name}`} />
            <div className="image-bar">
              <span>{index === 0 ? 'Ảnh đại diện' : `#${index + 1}`}</span>
              <span>
                <button type="button" aria-label={`Đưa ảnh ${index + 1} lên trước`} disabled={index === 0} onClick={() => move(index, index - 1)}>
                  ←
                </button>
                <button
                  type="button"
                  aria-label={`Đưa ảnh ${index + 1} ra sau`}
                  disabled={index === shown.length - 1}
                  onClick={() => move(index, index + 1)}
                >
                  →
                </button>
                <button
                  type="button"
                  className="danger"
                  aria-label={`Xóa ảnh ${index + 1}`}
                  disabled={remove.isPending}
                  onClick={() => {
                    if (window.confirm('Xóa ảnh này? Ảnh bị xóa khỏi kho ảnh, không khôi phục được.')) remove.mutate(image.id)
                  }}
                >
                  Xóa
                </button>
              </span>
            </div>
          </li>
        ))}
      </ol>

      {order && (
        <div className="pager">
          <button type="button" onClick={() => saveOrder.mutate(order.map((i) => i.id))} disabled={saveOrder.isPending}>
            Lưu thứ tự
          </button>
          <button type="button" onClick={() => setOrder(null)}>
            Hủy
          </button>
        </div>
      )}
    </section>
  )
}
