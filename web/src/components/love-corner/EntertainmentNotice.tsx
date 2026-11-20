import React from 'react';
import { Info } from 'lucide-react';

/** BR-LOV-02: mọi kết quả Tarot và Thần số học ghi rõ "Chỉ mang tính giải trí". */
export const ENTERTAINMENT_TEXT = 'Chỉ mang tính giải trí';

export const EntertainmentNotice: React.FC = () => (
  <p
    role="note"
    data-testid="entertainment-notice"
    className="flex items-center justify-center gap-2 rounded-xl border border-[#E8C9C4] dark:border-[#4A3436] bg-[#FDF3F1] dark:bg-[#2A1F21] px-4 py-2.5 text-sm font-semibold text-[#7D2529] dark:text-[#F0C2BA]"
  >
    <Info className="w-4 h-4 shrink-0" aria-hidden="true" />
    <span>{ENTERTAINMENT_TEXT}: không thay cho lời khuyên chuyên môn hay quyết định của hai bạn.</span>
  </p>
);
