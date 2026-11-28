import { Component, computed, input } from '@angular/core';
import {
  AlertTriangle, Bot, CalendarRange, CheckCircle2, CircleAlert, FileText, Info, LayoutDashboard,
  ListChecks, LucideAngularModule, LucideIconData, Menu, NotebookPen, OctagonAlert, Plus, Search,
  Settings, Sparkles, SquareCheckBig, X, Inbox, Trash2, Pencil, Copy, Download, RefreshCw, Check,
  List, Columns3, Calendar, ArrowRight, Link2, History, Clock, Tag, ChevronDown,
} from 'lucide-angular';

/** Single registry of icons used in the app, so usage stays consistent and tree-shakable. */
export const ICONS = {
  dashboard: LayoutDashboard,
  tasks: ListChecks,
  notes: NotebookPen,
  blockers: OctagonAlert,
  summary: FileText,
  weekly: CalendarRange,
  assistant: Bot,
  settings: Settings,
  sparkles: Sparkles,
  plus: Plus,
  search: Search,
  menu: Menu,
  close: X,
  success: CheckCircle2,
  error: CircleAlert,
  warning: AlertTriangle,
  info: Info,
  done: SquareCheckBig,
  inbox: Inbox,
  trash: Trash2,
  edit: Pencil,
  copy: Copy,
  download: Download,
  refresh: RefreshCw,
  check: Check,
  list: List,
  board: Columns3,
  calendar: Calendar,
  arrow: ArrowRight,
  link: Link2,
  history: History,
  clock: Clock,
  tag: Tag,
  chevron: ChevronDown,
} satisfies Record<string, LucideIconData>;

export type IconName = keyof typeof ICONS;

@Component({
  selector: 'app-icon',
  imports: [LucideAngularModule],
  template: `<lucide-icon [img]="icon()" [size]="size()" [strokeWidth]="1.75" aria-hidden="true" />`,
  styles: `:host { display: inline-flex; align-items: center; justify-content: center; line-height: 0; }`,
})
export class IconComponent {
  readonly name = input.required<IconName>();
  readonly size = input(18);
  protected readonly icon = computed(() => ICONS[this.name()]);
}
