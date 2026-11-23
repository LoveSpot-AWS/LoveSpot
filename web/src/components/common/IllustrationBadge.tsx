import React from 'react';
import { PLACEHOLDER_NOTE } from '../../services/placeholders';

/**
 * Nhãn nhỏ "Ảnh minh họa" đặt ở góc dưới bên trái của ảnh chờ (cha cần `relative`), để người dùng không hiểu nhầm là ảnh thật
 * của quán. Ảnh quá nhỏ (thumbnail) thì dùng tooltip `title` thay vì nhãn.
 */
export const IllustrationBadge: React.FC<{ className?: string }> = ({ className = '' }) => (
  <span
    data-testid="illustration-badge"
    className={`absolute bottom-1.5 left-1.5 z-10 pointer-events-none rounded bg-black/55 px-1.5 py-0.5 text-[10px] font-medium leading-tight text-white ${className}`}
  >
    {PLACEHOLDER_NOTE}
  </span>
);
