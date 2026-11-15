import React from 'react';
import { Search, X } from 'lucide-react';
import type { NamedItem } from '../../services/placeApi';

/** Khoảng giá mỗi người (đồng). Lọc theo khoảng giao nhau với giá của quán. */
export const PRICE_RANGES = [
  { key: 'all', label: 'Mọi mức giá' },
  { key: 'lt100', label: 'Dưới 100k', maxPrice: 100_000 },
  { key: '100-300', label: '100k – 300k', minPrice: 100_000, maxPrice: 300_000 },
  { key: '300-700', label: '300k – 700k', minPrice: 300_000, maxPrice: 700_000 },
  { key: 'gt700', label: 'Trên 700k', minPrice: 700_000 }
] as const;

export type PriceKey = (typeof PRICE_RANGES)[number]['key'];

interface FilterBarProps {
  q: string;
  onQChange: (q: string) => void;
  categories: NamedItem[];
  categoryId: number | null;
  onSelectCategory: (id: number | null) => void;
  tags: NamedItem[];
  tagIds: number[];
  onToggleTag: (id: number) => void;
  price: PriceKey;
  onPriceChange: (price: PriceKey) => void;
  onReset: () => void;
}

/** Bộ lọc địa điểm (UC-PLC-01): từ khóa, danh mục, tag (quán phải có tất cả tag đã chọn, BR-PLC-13), khoảng giá. */
export const FilterBar: React.FC<FilterBarProps> = ({
  q,
  onQChange,
  categories,
  categoryId,
  onSelectCategory,
  tags,
  tagIds,
  onToggleTag,
  price,
  onPriceChange,
  onReset
}) => {
  const active = q || categoryId !== null || tagIds.length > 0 || price !== 'all';

  return (
    <div className="flex flex-col gap-4">
      {/* Tìm theo tên */}
      <div className="relative">
        <Search className="w-4 h-4 text-[#9C8B8E] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
        <input
          type="search"
          aria-label="Tìm theo tên quán"
          placeholder="Tìm theo tên quán..."
          value={q}
          maxLength={100}
          onChange={(e) => onQChange(e.target.value)}
          className="w-full pl-10 pr-4 py-2.5 bg-white border border-[#E5DFD5] rounded-lg text-sm text-[#2B1E1E] placeholder-[#B5A8A6] focus:outline-none focus:border-[#4D1F22]"
        />
      </div>

      {/* Danh mục */}
      <div role="group" aria-label="Danh mục" className="flex items-center gap-2 overflow-x-auto pb-1 scrollbar-none">
        <button
          type="button"
          onClick={() => onSelectCategory(null)}
          aria-pressed={categoryId === null}
          className={`pill-tab cursor-pointer shrink-0 ${categoryId === null ? 'pill-tab-active' : 'pill-tab-inactive'}`}
        >
          Tất cả
        </button>
        {categories.map((c) => (
          <button
            key={c.id}
            type="button"
            onClick={() => onSelectCategory(c.id === categoryId ? null : c.id)}
            aria-pressed={categoryId === c.id}
            className={`pill-tab cursor-pointer shrink-0 ${categoryId === c.id ? 'pill-tab-active' : 'pill-tab-inactive'}`}
          >
            {c.name}
          </button>
        ))}
      </div>

      <div className="flex flex-col sm:flex-row sm:items-start gap-3 sm:gap-6 pt-3 border-t border-[#EBDAD7] text-xs">
        {/* Khoảng giá */}
        <label className="flex items-center gap-2 shrink-0">
          <span className="text-[#7A5E61] uppercase tracking-wider text-[11px]">Giá</span>
          <select
            aria-label="Khoảng giá"
            value={price}
            onChange={(e) => onPriceChange(e.target.value as PriceKey)}
            className="bg-white border border-[#E5DFD5] text-[#2B1E1E] text-xs py-2 px-3 rounded-lg focus:outline-none focus:border-[#4D1F22]"
          >
            {PRICE_RANGES.map((p) => (
              <option key={p.key} value={p.key}>
                {p.label}
              </option>
            ))}
          </select>
        </label>

        {/* Tag: chọn nhiều, quán phải có tất cả */}
        {tags.length > 0 && (
          <div role="group" aria-label="Tag" className="flex items-center gap-1.5 flex-wrap">
            <span className="text-[#7A5E61] uppercase tracking-wider text-[11px] mr-1">Tag</span>
            {tags.map((t) => {
              const on = tagIds.includes(t.id);
              return (
                <button
                  key={t.id}
                  type="button"
                  onClick={() => onToggleTag(t.id)}
                  aria-pressed={on}
                  className={`px-2.5 py-1 rounded-full border text-[11px] cursor-pointer transition-colors ${
                    on
                      ? 'bg-[#4D1F22] border-[#4D1F22] text-white'
                      : 'bg-white border-[#E5DFD5] text-[#7A5E61] hover:border-[#B83E4D] hover:text-[#4D1F22]'
                  }`}
                >
                  {t.name}
                </button>
              );
            })}
          </div>
        )}

        {active && (
          <button
            type="button"
            onClick={onReset}
            className="sm:ml-auto inline-flex items-center gap-1 text-[#B83E4D] hover:underline cursor-pointer shrink-0"
          >
            <X className="w-3.5 h-3.5" />
            Bỏ lọc
          </button>
        )}
      </div>
    </div>
  );
};
