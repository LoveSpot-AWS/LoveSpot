import React, { useState } from 'react';
import { EntertainmentNotice } from './EntertainmentNotice';
import {
  TarotCard,
  TarotSpreadMode,
  TAROT_TOPICS,
  THREE_CARD_POSITIONS,
  CARD_COVER_IMAGE,
  getRandomTarotCards
} from './tarotData';
import { RotateCcw, ChevronRight } from 'lucide-react';

interface TarotTabProps {
  onBackToLanding: () => void;
}

export const TarotTab: React.FC<TarotTabProps> = () => {
  const [spreadMode, setSpreadMode] = useState<TarotSpreadMode>('single');
  const [selectedTopic, setSelectedTopic] = useState<string>('overview');
  const [drawnCards, setDrawnCards] = useState<TarotCard[]>([]);
  const [revealedCards, setRevealedCards] = useState<boolean[]>([]);
  const [isShuffling, setIsShuffling] = useState<boolean>(false);
  const [selectedCardDetail, setSelectedCardDetail] = useState<number | null>(null);

  const startDraw = () => {
    setIsShuffling(true);
    setSelectedCardDetail(null);
    setDrawnCards([]);
    setRevealedCards([]);

    // Brief smooth shuffle simulation
    setTimeout(() => {
      const count = spreadMode === 'single' ? 1 : 3;
      const cards = getRandomTarotCards(count);
      setDrawnCards(cards);
      setRevealedCards(new Array(count).fill(false));
      setIsShuffling(false);
    }, 450);
  };

  const handleRevealCard = (index: number) => {
    setRevealedCards((prev) => {
      const next = [...prev];
      next[index] = true;
      return next;
    });
    setSelectedCardDetail(index);
  };

  const handleRevealAll = () => {
    setRevealedCards(new Array(drawnCards.length).fill(true));
    if (selectedCardDetail === null) {
      setSelectedCardDetail(0);
    }
  };

  const allRevealed = drawnCards.length > 0 && revealedCards.every(Boolean);

  return (
    <div className="space-y-8 animate-fadeIn">
      {/* Control Panel: Mode & Topic Selector */}
      <div className="bg-[#FFFFFF] dark:bg-[#251D1E] rounded-2xl p-5 sm:p-7 border border-[#EBDAD7] dark:border-[#3A2A2D] shadow-[0_4px_20px_rgba(77,31,34,0.04)] space-y-5">
        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 pb-4 border-b border-[#F0E5E2] dark:border-[#332426]">
          <div>
            <h2 className="font-serif text-xl sm:text-2xl text-[#7D2529] dark:text-[#E8A598] font-bold">
              Tarot Tình Yêu
            </h2>
            <p className="text-xs sm:text-sm text-[#7A5E61] dark:text-[#B59A9C] mt-0.5">
              Rút bài lắng nghe thông điệp và lời khuyên chân thành cho chuyện tình cảm
            </p>
          </div>

          {/* Mode Switcher: 1 Lá vs 3 Lá */}
          <div className="inline-flex p-1 bg-[#FAF7F2] dark:bg-[#1C1617] rounded-full border border-[#EBDAD7] dark:border-[#3A2A2D] self-start sm:self-auto">
            <button
              onClick={() => {
                setSpreadMode('single');
                setDrawnCards([]);
                setRevealedCards([]);
                setSelectedCardDetail(null);
              }}
              className={`px-4 py-1.5 rounded-full text-xs font-medium transition-all cursor-pointer ${
                spreadMode === 'single'
                  ? 'bg-[#7D2529] text-white shadow-xs font-semibold'
                  : 'text-[#7A5E61] dark:text-[#B59A9C] hover:text-[#4D1F22] dark:hover:text-[#FAF2F0]'
              }`}
            >
              1 Lá Bài (Ngày Hôm Nay)
            </button>
            <button
              onClick={() => {
                setSpreadMode('three');
                setDrawnCards([]);
                setRevealedCards([]);
                setSelectedCardDetail(null);
              }}
              className={`px-4 py-1.5 rounded-full text-xs font-medium transition-all cursor-pointer ${
                spreadMode === 'three'
                  ? 'bg-[#7D2529] text-white shadow-xs font-semibold'
                  : 'text-[#7A5E61] dark:text-[#B59A9C] hover:text-[#4D1F22] dark:hover:text-[#FAF2F0]'
              }`}
            >
              3 Lá Bài (Hành Trình Tình Cảm)
            </button>
          </div>
        </div>

        {/* Topics Row */}
        <div>
          <label className="block text-xs uppercase tracking-wider text-[#7A5E61] dark:text-[#B59A9C] font-semibold mb-2.5">
            Chủ đề bạn đang quan tâm:
          </label>
          <div className="grid grid-cols-2 sm:grid-cols-4 gap-2.5">
            {TAROT_TOPICS.map((topic) => (
              <button
                key={topic.id}
                onClick={() => setSelectedTopic(topic.id)}
                className={`p-3 rounded-xl text-left border transition-all cursor-pointer ${
                  selectedTopic === topic.id
                    ? 'bg-[#FDF6F5] dark:bg-[#2F2123] border-[#7D2529] text-[#7D2529] dark:text-[#E8A598] shadow-2xs font-medium'
                    : 'bg-[#FAF7F2] dark:bg-[#1C1617] border-[#EBDAD7] dark:border-[#3A2A2D] text-[#4D1F22] dark:text-[#FAF2F0] hover:border-[#B84E53]'
                }`}
              >
                <div className="text-xs sm:text-sm font-semibold">{topic.label}</div>
                <div className="text-[11px] text-[#7A5E61] dark:text-[#A89294] line-clamp-1 mt-0.5">
                  {topic.subtitle}
                </div>
              </button>
            ))}
          </div>
        </div>
      </div>

      {/* Interactive Deck & Card Board */}
      <div className="bg-[#FAF7F2] dark:bg-[#1D1718] rounded-3xl p-6 sm:p-10 border border-[#EBDAD7] dark:border-[#3A2A2D] text-center min-h-[380px] flex flex-col items-center justify-center relative overflow-hidden">
        {drawnCards.length === 0 ? (
          /* Initial State: Deck Ready */
          <div className="space-y-6 max-w-md mx-auto py-8">
            <div className="relative w-36 h-56 mx-auto cursor-pointer group" onClick={startDraw}>
              {/* Stacked effect behind */}
              <div className="absolute inset-0 bg-[#7D2529] rounded-xl transform -rotate-3 translate-x-1 translate-y-1 opacity-20" />
              <div className="absolute inset-0 bg-[#B84E53] rounded-xl transform rotate-2 -translate-x-1 -translate-y-1 opacity-30" />
              <div className="relative w-full h-full rounded-xl overflow-hidden shadow-[0_10px_25px_rgba(77,31,34,0.18)] border-2 border-[#EBDAD7] dark:border-[#523337] group-hover:scale-105 group-hover:-translate-y-1 transition-all duration-300">
                <img
                  src={CARD_COVER_IMAGE}
                  alt="Mặt sau bộ bài Tarot"
                  className="w-full h-full object-cover"
                />
              </div>
            </div>

            <div className="space-y-2">
              <h3 className="font-serif text-lg sm:text-xl text-[#332523] dark:text-[#FAF2F0] font-bold">
                Bộ bài 22 Lá Ẩn Chính đã sẵn sàng
              </h3>
              <p className="text-xs sm:text-sm text-[#7A5E61] dark:text-[#B59A9C] max-w-sm mx-auto leading-relaxed">
                Hãy hít một hơi thở sâu, tập trung vào người bạn đang nghĩ tới hoặc cảm xúc tình cảm hiện tại, sau đó bấm rút bài.
              </p>
            </div>

            <button
              onClick={startDraw}
              disabled={isShuffling}
              className="bg-[#7D2529] hover:bg-[#661D21] text-white px-8 py-3 rounded-full text-xs sm:text-sm font-semibold uppercase tracking-wider shadow-md hover:shadow-lg transition-all cursor-pointer active:scale-95 disabled:opacity-50"
            >
              {isShuffling ? 'Đang xáo bài...' : `Rút ${spreadMode === 'single' ? '1 Lá Bài' : '3 Lá Bài'}`}
            </button>
          </div>
        ) : (
          /* Drawn Cards State */
          <div className="w-full space-y-8">
            <EntertainmentNotice />
            <div className="flex flex-col sm:flex-row items-center justify-between gap-3 text-left">
              <div>
                <span className="text-xs font-semibold uppercase tracking-widest text-[#B84E53] dark:text-[#E8A598]">
                  {spreadMode === 'single' ? 'Trải Bài 1 Lá' : 'Trải Bài 3 Lá'}
                </span>
                <p className="text-xs text-[#7A5E61] dark:text-[#B59A9C] mt-0.5">
                  Bấm vào từng lá bài để lật mở thông điệp
                </p>
              </div>

              <div className="flex items-center gap-2">
                {!allRevealed && (
                  <button
                    onClick={handleRevealAll}
                    className="text-xs font-semibold text-[#7D2529] dark:text-[#E8A598] hover:underline px-3 py-1.5 cursor-pointer"
                  >
                    Lật tất cả
                  </button>
                )}
                <button
                  onClick={startDraw}
                  className="inline-flex items-center gap-1.5 text-xs text-[#7A5E61] dark:text-[#B59A9C] hover:text-[#7D2529] dark:hover:text-[#FAF2F0] border border-[#EBDAD7] dark:border-[#3A2A2D] bg-white dark:bg-[#251D1E] px-3.5 py-1.5 rounded-full transition-colors cursor-pointer"
                >
                  <RotateCcw className="w-3.5 h-3.5" />
                  <span>Rút lại</span>
                </button>
              </div>
            </div>

            {/* Cards Display Grid */}
            <div
              className={`grid gap-6 sm:gap-8 justify-center items-center ${
                spreadMode === 'single' ? 'grid-cols-1 max-w-[240px] mx-auto' : 'grid-cols-1 sm:grid-cols-3 max-w-4xl mx-auto'
              }`}
            >
              {drawnCards.map((card, idx) => {
                const isRevealed = revealedCards[idx];
                const positionInfo = spreadMode === 'three' ? THREE_CARD_POSITIONS[idx] : null;
                const isSelected = selectedCardDetail === idx;

                return (
                  <div key={card.id} className="flex flex-col items-center space-y-3">
                    {positionInfo && (
                      <div className="text-center min-h-[40px]">
                        <span className="text-[11px] font-bold uppercase tracking-wider text-[#7D2529] dark:text-[#E8A598] block">
                          {positionInfo.title}
                        </span>
                        <span className="text-[10px] text-[#7A5E61] dark:text-[#A89294] block">
                          {positionInfo.subtitle}
                        </span>
                      </div>
                    )}

                    {/* Card container with 3D Flip */}
                    <div
                      onClick={() => {
                        if (!isRevealed) handleRevealCard(idx);
                        else setSelectedCardDetail(idx);
                      }}
                      className="w-48 sm:w-52 h-72 sm:h-80 perspective cursor-pointer group"
                      role="button"
                      tabIndex={0}
                      aria-label={`Lá bài ${idx + 1}: ${isRevealed ? card.name : 'Chưa lật'}`}
                    >
                      <div
                        className={`relative w-full h-full rounded-2xl transition-transform duration-700 transform-style-3d shadow-[0_8px_25px_rgba(77,31,34,0.12)] group-hover:shadow-[0_12px_30px_rgba(77,31,34,0.2)] ${
                          isSelected ? 'ring-2 ring-[#7D2529] ring-offset-2' : ''
                        } ${isRevealed ? 'rotate-y-180' : ''}`}
                      >
                        {/* Back Face (Face down) */}
                        <div className="absolute inset-0 w-full h-full rounded-2xl overflow-hidden backface-hidden border-2 border-[#EBDAD7] dark:border-[#4D3236]">
                          <img
                            src={CARD_COVER_IMAGE}
                            alt="Mặt sau bài"
                            className="w-full h-full object-cover"
                          />
                          <div className="absolute inset-0 bg-[#7D2529]/10 group-hover:bg-transparent transition-colors" />
                          <div className="absolute bottom-3 inset-x-0 text-center">
                            <span className="bg-[#FFFFFF]/90 text-[#7D2529] text-[10px] font-bold uppercase tracking-wider px-2.5 py-1 rounded-full shadow-xs">
                              Bấm để lật
                            </span>
                          </div>
                        </div>

                        {/* Front Face (Revealed) */}
                        <div className="absolute inset-0 w-full h-full rounded-2xl overflow-hidden backface-hidden rotate-y-180 border-2 border-[#F0E5E2] dark:border-[#4D3236] bg-[#FFFFFF] dark:bg-[#251D1E] flex flex-col">
                          <div className="relative flex-1 overflow-hidden bg-[#FAF7F2]">
                            <img
                              src={card.image}
                              alt={card.name}
                              className="w-full h-full object-cover object-top"
                              loading="lazy"
                            />
                          </div>
                          <div className="p-2.5 bg-[#FFFFFF] dark:bg-[#251D1E] border-t border-[#F0E5E2] dark:border-[#3A2A2D] text-center">
                            <span className="text-[10px] font-bold text-[#7A5E61] dark:text-[#A89294] block uppercase">
                              {card.romanNumeral} · {card.englishName}
                            </span>
                            <span className="text-sm font-serif font-bold text-[#7D2529] dark:text-[#FAF2F0] block truncate">
                              {card.name}
                            </span>
                          </div>
                        </div>
                      </div>
                    </div>
                  </div>
                );
              })}
            </div>

            {/* Detailed Interpretation of the Selected / Revealed Card */}
            {selectedCardDetail !== null && drawnCards[selectedCardDetail] && (
              <div className="bg-[#FFFFFF] dark:bg-[#251D1E] rounded-2xl p-6 sm:p-8 border border-[#EBDAD7] dark:border-[#3A2A2D] shadow-[0_6px_25px_rgba(77,31,34,0.06)] text-left space-y-6 max-w-3xl mx-auto mt-8 animate-fadeIn">
                <div className="flex flex-col sm:flex-row sm:items-baseline justify-between gap-2 pb-4 border-b border-[#F0E5E2] dark:border-[#332426]">
                  <div>
                    <div className="flex items-center gap-2">
                      <span className="text-xs uppercase tracking-wider text-[#B84E53] dark:text-[#E8A598] font-bold">
                        Lá số {drawnCards[selectedCardDetail].romanNumeral}
                      </span>
                      {spreadMode === 'three' && (
                        <span className="text-xs text-[#7A5E61] dark:text-[#A89294]">
                          • Vị trí: {THREE_CARD_POSITIONS[selectedCardDetail].title}
                        </span>
                      )}
                    </div>
                    <h3 className="font-serif text-2xl text-[#7D2529] dark:text-[#FAF2F0] font-bold mt-1">
                      {drawnCards[selectedCardDetail].name}{' '}
                      <span className="text-base text-[#7A5E61] dark:text-[#B59A9C] font-sans font-normal">
                        ({drawnCards[selectedCardDetail].englishName})
                      </span>
                    </h3>
                  </div>

                  <span className="text-xs text-[#7A5E61] dark:text-[#A89294] italic">
                    {drawnCards[selectedCardDetail].keywords}
                  </span>
                </div>

                {/* Love Meaning */}
                <div className="space-y-1.5">
                  <h4 className="text-xs uppercase tracking-wider font-bold text-[#7D2529] dark:text-[#E8A598]">
                    Thông điệp tình cảm
                  </h4>
                  <p className="text-sm text-[#332523] dark:text-[#FAF2F0] leading-relaxed">
                    {drawnCards[selectedCardDetail].loveMeaning}
                  </p>
                </div>

                {/* Practical Advice based on topic */}
                <div className="space-y-1.5">
                  <h4 className="text-xs uppercase tracking-wider font-bold text-[#7D2529] dark:text-[#E8A598]">
                    Lời khuyên thiết thực
                  </h4>
                  <p className="text-sm text-[#7A5E61] dark:text-[#D1C2C4] leading-relaxed">
                    {selectedTopic === 'single'
                      ? drawnCards[selectedCardDetail].singleAdvice
                      : selectedTopic === 'couple'
                      ? drawnCards[selectedCardDetail].coupleAdvice
                      : drawnCards[selectedCardDetail].advice}
                  </p>
                </div>

                {/* Self-Reflection Question */}
                <div className="p-4 bg-[#FAF7F2] dark:bg-[#1E1718] rounded-xl border-l-3 border-[#7D2529] dark:border-[#B84E53]">
                  <p className="text-xs font-semibold text-[#7D2529] dark:text-[#E8A598] mb-1">
                    Câu hỏi tự chiêm nghiệm:
                  </p>
                  <p className="text-sm italic text-[#4D1F22] dark:text-[#FAF2F0]">
                    "{drawnCards[selectedCardDetail].question}"
                  </p>
                </div>

                {/* Switch between cards if in 3-card spread */}
                {spreadMode === 'three' && (
                  <div className="flex items-center justify-between pt-3 border-t border-[#F0E5E2] dark:border-[#332426]">
                    <span className="text-xs text-[#7A5E61] dark:text-[#A89294]">
                      Xem thông điệp các lá khác:
                    </span>
                    <div className="flex gap-2">
                      {drawnCards.map((c, i) => (
                        <button
                          key={c.id}
                          onClick={() => setSelectedCardDetail(i)}
                          className={`text-xs px-3 py-1 rounded-full border transition-colors cursor-pointer ${
                            selectedCardDetail === i
                              ? 'bg-[#7D2529] text-white border-[#7D2529]'
                              : 'bg-white dark:bg-[#251D1E] text-[#7A5E61] dark:text-[#B59A9C] border-[#EBDAD7] dark:border-[#3A2A2D]'
                          }`}
                        >
                          Lá {i + 1}
                        </button>
                      ))}
                    </div>
                  </div>
                )}
              </div>
            )}
          </div>
        )}
      </div>

      {/* Philosophy & Disclaimer Note */}
      <div className="text-center max-w-xl mx-auto pt-2 pb-6 text-xs text-[#7A5E61] dark:text-[#A89294] leading-relaxed">
        <p>
          Tarot là một công cụ hỗ trợ chiêm nghiệm tâm lý và gợi mở góc nhìn. Hạnh phúc thật sự luôn nằm ở sự chân thành, lắng nghe và nỗ lực cùng nhau vun đắp mỗi ngày của hai bạn.
        </p>
        {/* Nguồn ảnh lá bài; nguồn bản scan chờ nhóm AI xác nhận (TODO.md). */}
        <p data-testid="tarot-credit" className="mt-2 text-[11px] opacity-80">
          Tranh Rider-Waite-Smith (1909) của Pamela Colman Smith
        </p>
      </div>
    </div>
  );
};
