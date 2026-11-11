import React from 'react';

export const Footer: React.FC = () => {
  return (
    <footer className="bg-[#F9EEEB] border-t border-[#EBDAD7] py-12 sm:py-16 text-xs text-[#7A5E61] transition-colors">
      <div className="max-w-[1200px] mx-auto px-4 sm:px-6 flex flex-col md:flex-row items-center justify-between gap-8">
        <div>
          <div className="flex items-center justify-center md:justify-start gap-2 text-[#4D1F22] font-semibold tracking-wider uppercase font-sans">
            <span className="font-bold">Couple Assistant</span>
            <span className="text-[#B83E4D]">•</span>
            <span className="text-[#7A5E61] font-normal">TP. Hồ Chí Minh</span>
          </div>
        </div>

        <div className="flex flex-col items-center md:items-end gap-2 text-center md:text-right">
          <div className="flex flex-wrap items-center justify-center md:justify-end gap-x-6 gap-y-2 text-[#7A5E61] font-medium uppercase tracking-wider text-[11px]">
            <a href="#hero" className="hover:text-[#B83E4D] transition-colors py-1">Trang Chủ</a>
            <a href="#itinerary" className="hover:text-[#B83E4D] transition-colors py-1">Lịch Trình Hẹn Hò</a>
            <a href="#privacy" className="hover:text-[#B83E4D] transition-colors py-1">Quyền Riêng Tư</a>
          </div>
          <p className="text-[#7A5E61]/80 text-[10px] tracking-wide mt-2 font-sans max-w-md">
            © 2026 Couple Assistant. Dữ liệu địa điểm & bản đồ bao gồm nguồn từ ©{' '}
            <a
              href="https://www.openstreetmap.org/copyright"
              target="_blank"
              rel="noopener noreferrer"
              className="underline hover:text-[#B83E4D] transition-colors"
            >
              OpenStreetMap
            </a>{' '}
            contributors (ODbL) và cộng đồng ẩm thực TP.HCM.
          </p>
        </div>
      </div>
    </footer>
  );
};
