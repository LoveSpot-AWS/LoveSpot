import React, { useEffect, useRef } from 'react';
import gsap from 'gsap';
import { ScrollTrigger } from 'gsap/ScrollTrigger';
import { ArrowUpRight, MapPin } from 'lucide-react';
import { Restaurant } from '../../types';
import { creditOf, isPlaceholderImage, placeholderAlt, placeholderImage, type PhotoCredit } from '../../services/placeholders';
import { IllustrationBadge } from '../common/IllustrationBadge';

gsap.registerPlugin(ScrollTrigger);

interface FeaturedLocation {
  id: string;
  name: string;
  image: string;
  /** Ảnh minh họa theo danh mục (quán chưa có ảnh thật). */
  illustration: boolean;
  credit?: PhotoCredit;
  alt: string;
  objectPosition: string;
}

/** 4 quán nổi bật lấy từ API (BR-PLC-20: hoạt động 30 ngày, thiếu thì quán mới cập nhật); chưa có ảnh thì dùng ảnh minh họa. */
function toFeaturedLocations(restaurants: Restaurant[]): FeaturedLocation[] {
  return restaurants.slice(0, 4).map((r) => {
    const illustration = r.image_is_placeholder ?? isPlaceholderImage(r.image_url);
    const image = illustration ? r.image_url || placeholderImage(r.id, r.category) : r.image_url;
    return {
      id: r.id,
      name: r.name,
      image,
      illustration,
      credit: illustration ? r.image_credit ?? creditOf(image) : undefined,
      alt: illustration ? placeholderAlt(r.name, r.category) : r.name,
      objectPosition: 'center'
    };
  });
}

interface FeaturedGridProps {
  restaurants?: Restaurant[];
  onSelectRestaurant?: (restaurant: Restaurant) => void;
  onViewAll: () => void;
}

export const FeaturedGrid: React.FC<FeaturedGridProps> = ({
  restaurants = [],
  onSelectRestaurant,
  onViewAll
}) => {
  const FEATURED_LOCATIONS = toFeaturedLocations(restaurants);
  const handleCardClick = (id: string) => {
    const matched = restaurants.find((r) => r.id === id);
    if (matched && onSelectRestaurant) onSelectRestaurant(matched);
    else onViewAll();
  };

  const sectionRef = useRef<HTMLDivElement>(null);
  const tagRef = useRef<HTMLDivElement>(null);
  const headlineRef = useRef<HTMLHeadingElement>(null);
  const viewAllBtnRef = useRef<HTMLButtonElement>(null);
  const cardsRef = useRef<(HTMLDivElement | null)[]>([]);
  const imageRefs = useRef<(HTMLImageElement | null)[]>([]);

  useEffect(() => {
    // Respect user's motion preferences
    const prefersReducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

    const ctx = gsap.context(() => {
      if (prefersReducedMotion) {
        // Instant graceful reveal without motion displacement
        gsap.fromTo(
          [tagRef.current, headlineRef.current, viewAllBtnRef.current, ...cardsRef.current],
          { opacity: 0 },
          {
            opacity: 1,
            duration: 0.5,
            stagger: 0.05,
            scrollTrigger: {
              trigger: sectionRef.current,
              start: 'top 85%',
              toggleActions: 'play none none none'
            }
          }
        );
        return;
      }

      // 1. Editorial Header Reveal (Subline first, then Headline and Action Button)
      const headerTimeline = gsap.timeline({
        scrollTrigger: {
          trigger: sectionRef.current,
          start: 'top 82%',
          toggleActions: 'play none none none'
        }
      });

      if (tagRef.current) {
        headerTimeline.fromTo(
          tagRef.current,
          { y: 16, opacity: 0 },
          { y: 0, opacity: 1, duration: 0.6, ease: 'power2.out' },
          0
        );
      }

      if (headlineRef.current) {
        headerTimeline.fromTo(
          headlineRef.current,
          { y: 28, opacity: 0 },
          { y: 0, opacity: 1, duration: 0.85, ease: 'power3.out' },
          0.1
        );
      }

      if (viewAllBtnRef.current) {
        headerTimeline.fromTo(
          viewAllBtnRef.current,
          { y: 20, opacity: 0 },
          { y: 0, opacity: 1, duration: 0.7, ease: 'power2.out' },
          0.2
        );
      }

      // 2. Staggered Cards Entrance (So le, mượt mà, cảm giác tạp chí cao cấp)
      const validCards = cardsRef.current.filter(Boolean) as HTMLDivElement[];
      if (validCards.length > 0) {
        gsap.fromTo(
          validCards,
          { y: 40, opacity: 0 },
          {
            y: 0,
            opacity: 1,
            duration: 0.9,
            stagger: 0.12,
            ease: 'power3.out',
            scrollTrigger: {
              trigger: validCards[0],
              start: 'top 86%',
              toggleActions: 'play none none none'
            }
          }
        );
      }

      // 3. Subtle Parallax for Card Images (Chỉ kích hoạt trên Desktop/Tablet >= 640px)
      ScrollTrigger.matchMedia({
        '(min-width: 640px)': () => {
          const validImages = imageRefs.current.filter(Boolean) as HTMLImageElement[];
          validImages.forEach((img) => {
            gsap.fromTo(
              img,
              { yPercent: -3 },
              {
                yPercent: 3,
                ease: 'none',
                scrollTrigger: {
                  trigger: img,
                  start: 'top bottom',
                  end: 'bottom top',
                  scrub: 1.2
                }
              }
            );
          });
        }
      });
    }, sectionRef);

    return () => {
      ctx.revert(); // Ensure clean unmount and no memory leaks
    };
  }, [restaurants.length]);

  return (
    <section
      ref={sectionRef}
      className="bg-[#F8F6F1] py-16 sm:py-24 lg:py-28 border-b border-black/[0.08] transition-colors"
    >
      <div className="max-w-[1240px] mx-auto px-4 sm:px-6">
        {/* Section Header */}
        <div className="flex flex-col md:flex-row md:items-end justify-between mb-10 sm:mb-14">
          <div>
            <div
              ref={tagRef}
              className="inline-flex items-center gap-2 text-[11px] sm:text-xs uppercase tracking-[0.2em] text-[#8C827A] font-medium mb-2.5 sm:mb-3"
            >
              <MapPin className="w-3.5 h-3.5 text-[#C5A880]" />
              <span>Bộ Sưu Tập Tuyển Chọn Sài Gòn</span>
            </div>
            <h2
              ref={headlineRef}
              className="font-display-clarkson font-normal text-2xl sm:text-4xl md:text-[46px] text-[#1A1A1A] tracking-[-0.03em] uppercase leading-tight"
            >
              ĐỊA ĐIỂM HẸN HÒ BIỂU TƯỢNG
            </h2>
          </div>

          <button
            ref={viewAllBtnRef}
            onClick={onViewAll}
            className="group relative mt-5 md:mt-0 text-xs uppercase tracking-[0.15em] text-[#1A1A1A] hover:text-[#555555] flex items-center gap-2.5 cursor-pointer pb-1 self-start md:self-auto transition-colors"
          >
            <span className="font-medium">Xem Toàn Bộ Quán</span>
            <div className="w-6 h-6 rounded-full bg-black/[0.05] group-hover:bg-[#1A1A1A] text-[#1A1A1A] group-hover:text-white flex items-center justify-center transition-all duration-300">
              <ArrowUpRight className="w-3.5 h-3.5 group-hover:translate-x-0.5 group-hover:-translate-y-0.5 transition-transform duration-300" />
            </div>
            {/* Animated Underline on Hover */}
            <span className="absolute bottom-0 left-0 w-0 group-hover:w-full h-[1px] bg-[#1A1A1A] transition-all duration-300" />
          </button>
        </div>

        {/* 4-Column Grid of High-End Ivory Minimal Editorial Cards */}
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-5 sm:gap-6">
          {FEATURED_LOCATIONS.map((loc, idx) => (
            <div
              key={loc.id}
              ref={(el) => {
                cardsRef.current[idx] = el;
              }}
              role="button"
              tabIndex={0}
              aria-label={`Xem quán ${loc.name}`}
              onClick={() => handleCardClick(loc.id)}
              onKeyDown={(e) => {
                if (e.key === 'Enter' || e.key === ' ') {
                  e.preventDefault();
                  handleCardClick(loc.id);
                }
              }}
              className="cursor-pointer bg-white rounded-[14px] overflow-hidden border border-black/[0.07] shadow-[0_2px_12px_rgba(0,0,0,0.03)] flex flex-col will-change-transform h-[390px] sm:h-[430px] lg:h-[460px]"
            >
              {/* Card Image Container (Chiếm 78% diện tích, sáng rõ, không méo hình) */}
              <div className="relative flex-[0.78] overflow-hidden bg-[#ECE8E1] rounded-t-[14px]">
                <img
                  ref={(el) => {
                    imageRefs.current[idx] = el;
                  }}
                  src={loc.image}
                  alt={loc.alt}
                  loading="lazy"
                  className="w-full h-full object-cover will-change-transform"
                  style={{ objectPosition: loc.objectPosition }}
                />
                {loc.illustration && <IllustrationBadge credit={loc.credit} className="bottom-2.5 left-2.5" />}
              </div>

              {/* Card Bottom Bar (Chiếm 22% diện tích, chỉ chứa Tên địa điểm + Mũi tên vi tế) */}
              <div className="flex-[0.22] px-4 sm:px-5 py-3 sm:py-4 flex items-center justify-between bg-white border-t border-black/[0.05] rounded-b-[14px]">
                <h3 className="font-display-clarkson font-medium text-base sm:text-[17px] text-[#1A1A1A] tracking-[-0.01em] line-clamp-1">
                  {loc.name}
                </h3>
                <div className="w-7 h-7 sm:w-8 sm:h-8 rounded-full bg-[#F5F2EC] text-[#1A1A1A] flex items-center justify-center shrink-0 ml-2">
                  <ArrowUpRight className="w-3.5 h-3.5 sm:w-4 sm:h-4" />
                </div>
              </div>
            </div>
          ))}
        </div>
      </div>
    </section>
  );
};
