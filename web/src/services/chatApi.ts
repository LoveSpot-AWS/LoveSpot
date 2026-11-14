/**
 * Trợ lý chat AI (BR-AI-20..23), theo API LoveSpot:
 * - POST /api/ai/chat: gửi một tin, không trừ lượt AI; Member không giới hạn, Guest có giới hạn mỗi ngày (BR-AI-22);
 *   ngoài phạm vi thì inScope = false,
 *   câu từ chối cố định (BR-AI-21).
 * - Member: lịch sử lưu trên hệ thống (GET/DELETE /api/ai/chat/conversations). Guest: lịch sử chỉ trên trình duyệt,
 *   gửi kèm vài tin trước trong history (BR-AI-23).
 */
import { api } from './apiClient';
import type { components } from '../api/schema';

export type ChatPlace = components['schemas']['AiPlaceDto'];

export interface ChatTurn {
  role: 'user' | 'assistant';
  content: string;
}

export interface ChatReply {
  conversationId: string | null;
  inScope: boolean;
  answer: string;
  places: ChatPlace[];
  /** Guest: số câu còn hỏi được hôm nay trước khi phải đăng nhập (BR-AI-22); Member: null (không giới hạn). */
  guestChatsRemaining: number | null;
}

export interface ChatConversation {
  id: string;
  title: string;
  createdAt: string;
  updatedAt: string | null;
}

export interface ChatMessage {
  id: string;
  role: 'user' | 'assistant';
  content: string;
  places: ChatPlace[];
  createdAt: string;
}

interface Page<T> {
  items: T[];
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export const CHAT_MESSAGE_MAX = 500;
/** Số tin trước Guest gửi kèm (backend nhận tối đa 20, dùng 10 tin gần nhất). */
export const CHAT_HISTORY_TURNS = 10;

export function sendChat(message: string, conversationId?: string | null, history?: ChatTurn[]): Promise<ChatReply> {
  return api<ChatReply>('POST', '/api/ai/chat', {
    message,
    conversationId: conversationId ?? undefined,
    history: history && history.length > 0 ? history.slice(-CHAT_HISTORY_TURNS) : undefined
  });
}

export async function listChatConversations(): Promise<ChatConversation[]> {
  const page = await api<Page<ChatConversation>>('GET', '/api/ai/chat/conversations?page=1&pageSize=50');
  return page.items;
}

export function getChatConversation(id: string): Promise<{ id: string; title: string; messages: ChatMessage[] }> {
  return api('GET', `/api/ai/chat/conversations/${id}`);
}

export function deleteChatConversation(id: string): Promise<void> {
  return api('DELETE', `/api/ai/chat/conversations/${id}`);
}
