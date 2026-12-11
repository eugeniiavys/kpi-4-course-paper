import { clsx, type ClassValue } from 'clsx'
import { twMerge } from 'tailwind-merge'

/** Обʼєднує класи Tailwind з розвʼязанням конфліктів (стандартна утиліта shadcn/ui). */
export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs))
}
