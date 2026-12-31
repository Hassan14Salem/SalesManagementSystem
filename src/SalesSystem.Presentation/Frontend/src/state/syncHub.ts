/**
 * Centralized Reactive Event Bus for Cross-Module UI State Synchronization.
 * Ensures that when operations complete in one module (Sales, Purchasing, Inventory, Financial),
 * all dependent views, tables, and KPI summaries automatically refresh without full page reloads.
 */

export type SyncTopic =
  | "inventory:changed"
  | "purchasing:changed"
  | "sales:changed"
  | "financial:changed"
  | "dashboard:changed"
  | "catalog:changed"
  | "all:changed";

type SyncHandler = (topic: SyncTopic, data?: unknown) => void;

class SyncHub {
  private readonly listeners = new Map<SyncTopic, Set<SyncHandler>>();
  private pendingTopics = new Set<SyncTopic>();
  private dispatchTimer: number | null = null;

  public subscribe(topics: SyncTopic | SyncTopic[], handler: SyncHandler): () => void {
    const topicList = Array.isArray(topics) ? topics : [topics];
    for (const t of topicList) {
      let set = this.listeners.get(t);
      if (!set) {
        set = new Set();
        this.listeners.set(t, set);
      }
      set.add(handler);
    }

    return () => {
      for (const t of topicList) {
        this.listeners.get(t)?.delete(handler);
      }
    };
  }

  public publish(topic: SyncTopic, data?: unknown): void {
    this.pendingTopics.add(topic);

    if (this.dispatchTimer === null) {
      this.dispatchTimer = window.setTimeout(() => {
        this.flush(data);
      }, 50);
    }
  }

  public publishMultiple(topics: SyncTopic[], data?: unknown): void {
    for (const t of topics) {
      this.pendingTopics.add(t);
    }

    if (this.dispatchTimer === null) {
      this.dispatchTimer = window.setTimeout(() => {
        this.flush(data);
      }, 50);
    }
  }

  private flush(data?: unknown): void {
    this.dispatchTimer = null;
    const topicsToNotify = new Set(this.pendingTopics);
    this.pendingTopics.clear();

    const handled = new Set<SyncHandler>();

    for (const topic of topicsToNotify) {
      // Notify specific listeners
      const specific = this.listeners.get(topic);
      if (specific) {
        for (const fn of specific) {
          if (!handled.has(fn)) {
            handled.add(fn);
            try {
              fn(topic, data);
            } catch (err) {
              console.error(`[SyncHub] Error in handler for ${topic}:`, err);
            }
          }
        }
      }

      // Notify global "all:changed" listeners
      const allListeners = this.listeners.get("all:changed");
      if (allListeners) {
        for (const fn of allListeners) {
          if (!handled.has(fn)) {
            handled.add(fn);
            try {
              fn(topic, data);
            } catch (err) {
              console.error(`[SyncHub] Error in global handler:`, err);
            }
          }
        }
      }
    }
  }
}

export const syncHub = new SyncHub();
