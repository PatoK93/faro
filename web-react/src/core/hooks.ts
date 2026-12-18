import { useCallback, useEffect, useRef, useState } from 'react';

export interface Async<T> {
  data: T | undefined;
  error: unknown;
  loading: boolean;
  reload(): void;
}

/**
 * Runs an async read whenever `deps` change and ignores answers that arrive late (a newer request already replaced them). `fn` returns undefined to stay idle.
 * This is the React counterpart of Angular's rxResource: state in, request out, loading and error as values.
 * Corre una lectura asíncrona cuando cambian `deps` e ignora respuestas tardías. `fn` devuelve undefined para quedar quieto. Es el equivalente a rxResource de Angular.
 */
export function useAsync<T>(fn: () => Promise<T> | undefined, deps: readonly unknown[]): Async<T> {
  const [state, setState] = useState<{ data?: T; error?: unknown; loading: boolean }>({ loading: false });
  const [tick, setTick] = useState(0);
  const latest = useRef(fn);
  latest.current = fn;

  useEffect(() => {
    const p = latest.current();
    if (!p) {
      setState({ loading: false });
      return;
    }
    let stale = false;
    setState((s) => ({ data: s.data, loading: true }));
    p.then(
      (data) => !stale && setState({ data, loading: false }),
      (error: unknown) => !stale && setState({ error, loading: false }),
    );
    return () => {
      stale = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- the caller lists the inputs / quien llama lista las entradas
  }, [...deps, tick]);

  const reload = useCallback(() => setTick((t) => t + 1), []);
  return { data: state.data, error: state.error, loading: state.loading, reload };
}
