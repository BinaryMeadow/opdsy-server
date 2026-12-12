declare module 'react' {
  type Key = string | number | bigint;
  type ReactText = string | number;
  type ReactNode =
    | ReactElement
    | ReactPortal
    | ReactText
    | bigint
    | boolean
    | null
    | undefined
    | Iterable<ReactNode>
    | PromiseLike<ReactNode>;

  interface ReactElement<P = unknown, T = unknown> {
    type: T;
    props: P;
    key: string | null;
  }
  type ReactPortal = ReactElement;
  type FunctionComponentElement<P> = ReactElement<P>;
  type JSXElementConstructor<P> = (props: P) => ReactNode;

  interface FunctionComponent<P = object> {
    (props: P): ReactNode;
    displayName?: string;
  }
  type FC<P = object> = FunctionComponent<P>;
  type ComponentType<P = object> = FunctionComponent<P> | (new (props: P) => Component<P>);
  type ComponentProps<T> = T extends (props: infer P) => unknown ? P : never;
  type PropsWithChildren<P = unknown> = P & { children?: ReactNode };

  class Component<P = object, S = object> {
    constructor(props: P);
    readonly props: Readonly<P>;
    state: Readonly<S>;
    setState(state: Partial<S>): void;
    render(): ReactNode;
  }

  interface ErrorInfo {
    componentStack?: string | null;
  }

  interface MutableRefObject<T> {
    current: T;
  }
  interface RefObject<T> {
    current: T;
  }
  type RefCallback<T> = (instance: T | null) => void;
  type Ref<T> = RefCallback<T> | RefObject<T | null> | null;
  interface RefAttributes<T> {
    ref?: Ref<T> | undefined;
  }

  interface Context<T> {
    Provider: FC<ProviderProps<T>>;
    Consumer: FC<{ children: (value: T) => ReactNode }>;
    displayName?: string;
  }
  interface ProviderProps<T> {
    value: T;
    children?: ReactNode;
  }

  type Dispatch<A> = (value: A) => void;
  type SetStateAction<S> = S | ((previous: S) => S);
  type DependencyList = readonly unknown[];
  type EffectCallback = () => void | (() => void);
  type TransitionFunction = () => void | Promise<void>;

  function useState<S>(initial: S | (() => S)): [S, Dispatch<SetStateAction<S>>];
  function useState<S = undefined>(): [S | undefined, Dispatch<SetStateAction<S | undefined>>];
  function useReducer<S, A>(reducer: (state: S, action: A) => S, initial: S): [S, Dispatch<A>];
  function useEffect(effect: EffectCallback, deps?: DependencyList): void;
  function useLayoutEffect(effect: EffectCallback, deps?: DependencyList): void;
  function useMemo<T>(factory: () => T, deps: DependencyList): T;
  function useCallback<T extends (...args: never[]) => unknown>(
    callback: T,
    deps: DependencyList,
  ): T;
  function useRef<T>(initial: T): RefObject<T>;
  function useRef<T>(initial: T | null): RefObject<T | null>;
  function useContext<T>(context: Context<T>): T;
  function useId(): string;
  function useTransition(): [boolean, (callback: TransitionFunction) => void];
  function useDeferredValue<T>(value: T): T;
  function useSyncExternalStore<T>(
    subscribe: (onChange: () => void) => () => void,
    getSnapshot: () => T,
    getServerSnapshot?: () => T,
  ): T;
  function useDebugValue(value: unknown): void;
  function useOptimistic<S>(state: S): [S, (action: S) => void];
  function use<T>(usable: PromiseLike<T> | Context<T>): T;
  function createContext<T>(defaultValue: T): Context<T>;
  function createElement(type: unknown, props?: unknown, ...children: ReactNode[]): ReactElement;
  function cloneElement<P>(element: ReactElement<P>, props?: Partial<P>): ReactElement<P>;
  function isValidElement(value: unknown): value is ReactElement;
  function startTransition(callback: TransitionFunction): void;
  function memo<P>(component: FC<P>): FC<P>;
  function lazy<P>(factory: () => Promise<{ default: ComponentType<P> }>): FC<P>;
  function forwardRef<T, P = object>(
    render: (props: P, ref: Ref<T>) => ReactNode,
  ): ForwardRefExoticComponent<P & RefAttributes<T>>;
  function cache<T extends (...args: never[]) => unknown>(fn: T): T;
  function act(callback: () => void | Promise<void>): Promise<void>;

  type ForwardRefExoticComponent<P> = FC<P>;
  const Fragment: FC<{ children?: ReactNode; key?: Key }>;
  const StrictMode: FC<{ children?: ReactNode }>;
  const Suspense: FC<{ children?: ReactNode; fallback?: ReactNode }>;
  const Children: {
    toArray(children: ReactNode): ReactNode[];
    count(children: ReactNode): number;
  };

  interface CSSProperties {
    [property: string]: string | number | undefined;
  }

  interface SyntheticEvent<T = Element, E = Event> {
    nativeEvent: E;
    currentTarget: T;
    target: EventTarget;
    bubbles: boolean;
    defaultPrevented: boolean;
    type: string;
    preventDefault(): void;
    stopPropagation(): void;
  }
  interface UIEvent<T = Element, E = Event> extends SyntheticEvent<T, E> {
    detail: number;
  }
  interface MouseEvent<T = Element, E = globalThis.MouseEvent> extends UIEvent<T, E> {
    button: number;
    altKey: boolean;
    ctrlKey: boolean;
    metaKey: boolean;
    shiftKey: boolean;
    clientX: number;
    clientY: number;
  }
  interface KeyboardEvent<T = Element> extends UIEvent<T, globalThis.KeyboardEvent> {
    key: string;
    code: string;
    altKey: boolean;
    ctrlKey: boolean;
    metaKey: boolean;
    shiftKey: boolean;
  }
  type FocusEvent<T = Element> = SyntheticEvent<T, globalThis.FocusEvent>;
  type FormEvent<T = Element> = SyntheticEvent<T>;
  interface ChangeEvent<T = Element> extends SyntheticEvent<T> {
    target: EventTarget & T;
  }
  type ClipboardEvent<T = Element> = SyntheticEvent<T, globalThis.ClipboardEvent>;
  interface DragEvent<T = Element> extends MouseEvent<T, globalThis.DragEvent> {
    dataTransfer: DataTransfer;
  }
  type PointerEvent<T = Element> = MouseEvent<T, globalThis.PointerEvent>;
  type EventHandler<E> = (event: E) => void;

  type HTMLAttributeAnchorTarget = '_self' | '_blank' | '_parent' | '_top' | (string & {});
  type AriaRole = string;
  type Booleanish = boolean | 'true' | 'false';

  interface DOMAttributes<T> {
    children?: ReactNode;
    onClick?: EventHandler<MouseEvent<T>> | undefined;
    onDoubleClick?: EventHandler<MouseEvent<T>> | undefined;
    onMouseDown?: EventHandler<MouseEvent<T>> | undefined;
    onMouseEnter?: EventHandler<MouseEvent<T>> | undefined;
    onMouseLeave?: EventHandler<MouseEvent<T>> | undefined;
    onPointerDown?: EventHandler<PointerEvent<T>> | undefined;
    onKeyDown?: EventHandler<KeyboardEvent<T>> | undefined;
    onKeyUp?: EventHandler<KeyboardEvent<T>> | undefined;
    onFocus?: EventHandler<FocusEvent<T>> | undefined;
    onBlur?: EventHandler<FocusEvent<T>> | undefined;
    onChange?: EventHandler<ChangeEvent<T>> | undefined;
    onInput?: EventHandler<FormEvent<T>> | undefined;
    onSubmit?: EventHandler<FormEvent<T>> | undefined;
    onReset?: EventHandler<FormEvent<T>> | undefined;
    onScroll?: EventHandler<UIEvent<T>> | undefined;
    onLoad?: EventHandler<SyntheticEvent<T>> | undefined;
    onError?: EventHandler<SyntheticEvent<T>> | undefined;
    onCancel?: EventHandler<SyntheticEvent<T>> | undefined;
    onClose?: EventHandler<SyntheticEvent<T>> | undefined;
    onToggle?: EventHandler<SyntheticEvent<T>> | undefined;
    onDragStart?: EventHandler<DragEvent<T>> | undefined;
    onDragEnter?: EventHandler<DragEvent<T>> | undefined;
    onDragOver?: EventHandler<DragEvent<T>> | undefined;
    onDragLeave?: EventHandler<DragEvent<T>> | undefined;
    onDragEnd?: EventHandler<DragEvent<T>> | undefined;
    onLoadedMetadata?: EventHandler<SyntheticEvent<T>> | undefined;
    onTimeUpdate?: EventHandler<SyntheticEvent<T>> | undefined;
    onPlay?: EventHandler<SyntheticEvent<T>> | undefined;
    onPause?: EventHandler<SyntheticEvent<T>> | undefined;
    onEnded?: EventHandler<SyntheticEvent<T>> | undefined;
    onDrop?: EventHandler<DragEvent<T>> | undefined;
    onPaste?: EventHandler<ClipboardEvent<T>> | undefined;
  }

  interface HTMLAttributes<T> extends DOMAttributes<T> {
    accessKey?: string | undefined;
    className?: string | undefined;
    dir?: string | undefined;
    hidden?: boolean | undefined;
    id?: string | undefined;
    lang?: string | undefined;
    role?: AriaRole | undefined;
    tabIndex?: number | undefined;
    title?: string | undefined;
    translate?: 'yes' | 'no' | undefined;
    inert?: boolean | undefined;
    inputMode?: string | undefined;
    spellCheck?: Booleanish | undefined;
    draggable?: Booleanish | undefined;
    style?: CSSProperties | undefined;
    suppressHydrationWarning?: boolean | undefined;
  }

  interface AllHTMLAttributes<T> extends HTMLAttributes<T> {
    accept?: string | undefined;
    action?: string | undefined;
    alt?: string | undefined;
    autoComplete?: string | undefined;
    autoFocus?: boolean | undefined;
    checked?: boolean | undefined;
    colSpan?: number | undefined;
    cols?: number | undefined;
    content?: string | undefined;
    controls?: boolean | undefined;
    dateTime?: string | undefined;
    decoding?: 'async' | 'auto' | 'sync' | undefined;
    defaultChecked?: boolean | undefined;
    defaultValue?: string | number | readonly string[] | undefined;
    disabled?: boolean | undefined;
    download?: unknown;
    encType?: string | undefined;
    form?: string | undefined;
    height?: number | string | undefined;
    high?: number | undefined;
    href?: string | undefined;
    hrefLang?: string | undefined;
    kind?: string | undefined;
    htmlFor?: string | undefined;
    label?: string | undefined;
    list?: string | undefined;
    loading?: 'eager' | 'lazy' | undefined;
    low?: number | undefined;
    max?: number | string | undefined;
    maxLength?: number | undefined;
    method?: string | undefined;
    min?: number | string | undefined;
    minLength?: number | undefined;
    multiple?: boolean | undefined;
    name?: string | undefined;
    noValidate?: boolean | undefined;
    open?: boolean | undefined;
    optimum?: number | undefined;
    pattern?: string | undefined;
    placeholder?: string | undefined;
    preload?: 'none' | 'metadata' | 'auto' | undefined;
    readOnly?: boolean | undefined;
    rel?: string | undefined;
    required?: boolean | undefined;
    rows?: number | undefined;
    rowSpan?: number | undefined;
    sandbox?: string | undefined;
    scope?: string | undefined;
    selected?: boolean | undefined;
    size?: number | undefined;
    sizes?: string | undefined;
    span?: number | undefined;
    src?: string | undefined;
    srcSet?: string | undefined;
    start?: number | undefined;
    step?: number | string | undefined;
    target?: HTMLAttributeAnchorTarget | undefined;
    type?: string | undefined;
    value?: string | number | readonly string[] | undefined;
    width?: number | string | undefined;
    wrap?: string | undefined;
  }

  type HTMLProps<T> = AllHTMLAttributes<T> & RefAttributes<T> & { key?: Key | null | undefined };
  type AnchorHTMLAttributes<T> = AllHTMLAttributes<T>;
  type FormHTMLAttributes<T> = AllHTMLAttributes<T>;
  type ButtonHTMLAttributes<T> = AllHTMLAttributes<T>;
  type InputHTMLAttributes<T> = AllHTMLAttributes<T>;

  interface SVGAttributes<T> extends DOMAttributes<T> {
    className?: string | undefined;
    id?: string | undefined;
    role?: AriaRole | undefined;
    focusable?: Booleanish | 'auto' | undefined;
    viewBox?: string | undefined;
    xmlns?: string | undefined;
    width?: number | string | undefined;
    height?: number | string | undefined;
    x?: number | string | undefined;
    y?: number | string | undefined;
    d?: string | undefined;
    fill?: string | undefined;
    stroke?: string | undefined;
    strokeWidth?: number | string | undefined;
    strokeDasharray?: number | string | undefined;
    strokeDashoffset?: number | string | undefined;
    strokeLinecap?: 'butt' | 'round' | 'square' | undefined;
    strokeLinejoin?: 'miter' | 'round' | 'bevel' | undefined;
    shapeRendering?: string | undefined;
    points?: string | undefined;
    cx?: number | string | undefined;
    cy?: number | string | undefined;
    r?: number | string | undefined;
    rx?: number | string | undefined;
    ry?: number | string | undefined;
    x1?: number | string | undefined;
    y1?: number | string | undefined;
    x2?: number | string | undefined;
    y2?: number | string | undefined;
    transform?: string | undefined;
  }
  type SVGProps<T> = SVGAttributes<T> & RefAttributes<T> & { key?: Key | null | undefined };

  namespace JSX {
    type Element = ReactElement;
    type ElementType =
      string | JSXElementConstructor<never> | (new (props: never) => Component<never>);
    interface ElementClass {
      render(): ReactNode;
    }
    interface ElementAttributesProperty {
      props: object;
    }
    interface ElementChildrenAttribute {
      children: object;
    }
    interface IntrinsicAttributes {
      key?: Key | null | undefined;
    }
    type IntrinsicHtml = {
      [K in keyof HTMLElementTagNameMap]: HTMLProps<HTMLElementTagNameMap[K]>;
    };
    type IntrinsicSvg = {
      [K in keyof Omit<SVGElementTagNameMap, 'a' | 'script' | 'style' | 'title'>]: SVGProps<
        SVGElementTagNameMap[K]
      >;
    };
    interface IntrinsicElements extends IntrinsicHtml, IntrinsicSvg {}
  }
}

declare module 'react/jsx-runtime' {
  import type { JSX as ReactJsx, Key, ReactElement } from 'react';

  export namespace JSX {
    type Element = ReactJsx.Element;
    type ElementType = ReactJsx.ElementType;
    type ElementClass = ReactJsx.ElementClass;
    type ElementAttributesProperty = ReactJsx.ElementAttributesProperty;
    type ElementChildrenAttribute = ReactJsx.ElementChildrenAttribute;
    type IntrinsicAttributes = ReactJsx.IntrinsicAttributes;
    type IntrinsicElements = ReactJsx.IntrinsicElements;
  }

  export function jsx(type: unknown, props: unknown, key?: Key): ReactElement;
  export function jsxs(type: unknown, props: unknown, key?: Key): ReactElement;
  export const Fragment: unknown;
}

declare module 'react/jsx-dev-runtime' {
  export * from 'react/jsx-runtime';
}

declare module 'react-dom' {
  import type { ReactNode, ReactPortal } from 'react';

  export function createPortal(
    children: ReactNode,
    container: Element | DocumentFragment,
  ): ReactPortal;
  export function flushSync<R>(callback: () => R): R;
}

declare module 'react-dom/client' {
  import type { ReactNode } from 'react';

  export interface Root {
    render(children: ReactNode): void;
    unmount(): void;
  }

  export function createRoot(container: Element | DocumentFragment): Root;
}

declare module 'react-dom/server' {
  import type { ReactNode } from 'react';

  export function renderToStaticMarkup(element: ReactNode): string;
}
