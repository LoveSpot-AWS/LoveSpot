import React, { useState, useEffect } from 'react';
import { LoveCornerLanding } from './LoveCornerLanding';
import { TarotTab } from './TarotTab';
import { NumerologyTab } from './NumerologyTab';
import { ChevronLeft } from 'lucide-react';

interface LoveCornerPageProps {
  onNavigateHome: () => void;
  onNavigateItinerary?: () => void;
}

export const LoveCornerPage: React.FC<LoveCornerPageProps> = () => {
  const [internalView, setInternalView] = useState<'landing' | 'tarot' | 'numerology'>('landing');

  // Scroll to top when switching internal views
  useEffect(() => {
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }, [internalView]);

  return (
    <div className="min-h-screen bg-[#FFF9F7] dark:bg-[#161112] text-[#332523] dark:text-[#FAF2F0] pt-24 sm:pt-28 pb-16 px-4 sm:px-6 lg:px-8 transition-colors">
      <div className="max-w-[1140px] mx-auto space-y-6">
        {/* Back Navigation Button when inside Tarot or Numerology view */}
        {internalView !== 'landing' && (
          <div className="flex items-center justify-between pb-2 animate-fadeIn">
            <button
              onClick={() => setInternalView('landing')}
              className="inline-flex items-center gap-2 text-xs sm:text-sm font-medium text-[#7D2529] dark:text-[#E8A598] hover:text-[#B84E53] dark:hover:text-[#FAF2F0] py-2 px-3 -ml-3 rounded-lg hover:bg-[#FAF7F2] dark:hover:bg-[#251D1E] transition-all cursor-pointer group"
              aria-label="Quay lại Góc Tình Yêu"
            >
              <ChevronLeft className="w-4 h-4 group-hover:-translate-x-0.5 transition-transform" />
              <span>Quay lại Góc Tình Yêu</span>
            </button>

            <span className="text-xs uppercase tracking-widest text-[#7A5E61] dark:text-[#A89294]">
              {internalView === 'tarot' ? 'Trải Nghiệm Tarot' : 'Thần Số Học Pythagoras'}
            </span>
          </div>
        )}

        {/* View Switcher Container */}
        {internalView === 'landing' && (
          <LoveCornerLanding
            onSelectTarot={() => setInternalView('tarot')}
            onSelectNumerology={() => setInternalView('numerology')}
          />
        )}

        {internalView === 'tarot' && (
          <TarotTab onBackToLanding={() => setInternalView('landing')} />
        )}

        {internalView === 'numerology' && (
          <NumerologyTab onBackToLanding={() => setInternalView('landing')} />
        )}
      </div>
    </div>
  );
};
export default LoveCornerPage;
