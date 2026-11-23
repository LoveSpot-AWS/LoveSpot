import React from 'react';
import { PLACEHOLDER_NOTE, type PhotoCredit } from '../../services/placeholders';

interface IllustrationBadgeProps {
  /** Ghi công ảnh Unsplash: hiện "Ảnh minh họa · Ảnh: <tác giả> / Unsplash" có link (Unsplash API Guidelines). */
  credit?: PhotoCredit;
  /** overlay: nhãn nổi trên ảnh (cha cần `relative`); inline: một dòng chữ nhỏ, dùng khi ảnh quá nhỏ (thumbnail). */
  variant?: 'overlay' | 'inline';
  className?: string;
}

const stop = (e: React.SyntheticEvent) => e.stopPropagation();

/**
 * Ghi chú "Ảnh minh họa" cho ảnh chờ, để người dùng không hiểu nhầm là ảnh thật của quán; ảnh Unsplash kèm ghi công tác giả.
 * Link mở tab mới và không kích hoạt thẻ quán chứa nó (stopPropagation).
 */
export const IllustrationBadge: React.FC<IllustrationBadgeProps> = ({ credit, variant = 'overlay', className = '' }) => {
  const base =
    variant === 'overlay'
      ? 'absolute bottom-1.5 left-1.5 z-10 max-w-[calc(100%-0.75rem)] rounded bg-black/60 px-1.5 py-0.5 text-[10px] leading-tight text-white'
      : 'block text-[10px] leading-snug text-[#7A5E61]';
  const link = variant === 'overlay' ? 'underline underline-offset-2 hover:text-white/80' : 'underline underline-offset-2 hover:text-[#B83E4D]';
  return (
    <span data-testid="illustration-badge" className={`${base} ${className}`}>
      {PLACEHOLDER_NOTE}
      {credit && (
        <>
          {' · Ảnh: '}
          <a href={credit.authorUrl} target="_blank" rel="noopener noreferrer" onClick={stop} onKeyDown={stop} className={link}>
            {credit.author}
          </a>
          {' / '}
          <a href={credit.sourceUrl} target="_blank" rel="noopener noreferrer" onClick={stop} onKeyDown={stop} className={link}>
            Unsplash
          </a>
        </>
      )}
    </span>
  );
};
