import React, { useEffect, useState } from 'react';
import { Search, Loader2 } from 'lucide-react';
import { listPlaces } from '../../services/placeApi';
import type { Restaurant } from '../../types';

interface PlaceSearchProps {
  label: string;
  onPick: (place: Restaurant) => void;
  disabled?: boolean;
  autoFocus?: boolean;
}

/** Tìm địa điểm active theo tên để thêm vào plan hoặc đổi địa điểm của chặng. */
export const PlaceSearch: React.FC<PlaceSearchProps> = ({ label, onPick, disabled, autoFocus }) => {
  const [q, setQ] = useState('');
  const [results, setResults] = useState<Restaurant[]>([]);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    const text = q.trim();
    if (text.length < 2) {
      setResults([]);
      return;
    }
    let alive = true;
    setLoading(true);
    const t = setTimeout(() => {
      listPlaces({ q: text, pageSize: 6 })
        .then((r) => alive && setResults(r.items))
        .catch(() => alive && setResults([]))
        .finally(() => alive && setLoading(false));
    }, 250);
    return () => {
      alive = false;
      clearTimeout(t);
    };
  }, [q]);

  return (
    <div className="relative">
      <Search className="w-4 h-4 text-[#9C8B8E] absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
      <input
        type="search"
        aria-label={label}
        placeholder="Gõ tên quán (ít nhất 2 ký tự)..."
        value={q}
        disabled={disabled}
        autoFocus={autoFocus}
        onChange={(e) => setQ(e.target.value)}
        className="w-full pl-9 pr-9 py-2.5 bg-white border border-[#E5DFD5] rounded-lg text-sm focus:outline-none focus:border-[#4D1F22] disabled:opacity-60"
      />
      {loading && <Loader2 className="w-4 h-4 animate-spin text-[#9C8B8E] absolute right-3 top-1/2 -translate-y-1/2" />}
      {results.length > 0 && (
        <ul role="listbox" aria-label={`Kết quả: ${label}`} className="absolute z-20 mt-1 w-full bg-white border border-[#EBDAD7] rounded-lg shadow-lg max-h-64 overflow-auto">
          {results.map((p) => (
            <li key={p.id} role="option" aria-selected={false}>
              <button
                type="button"
                onClick={() => {
                  onPick(p);
                  setQ('');
                  setResults([]);
                }}
                className="w-full text-left px-3 py-2 hover:bg-[#FAF7F2] cursor-pointer"
              >
                <span className="block text-sm font-semibold text-[#2B1E1E]">{p.name}</span>
                <span className="block text-[11px] text-[#7A5E61] truncate">
                  {p.category} · {p.address}
                </span>
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
};
