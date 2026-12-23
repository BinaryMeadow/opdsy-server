import type { ReactNode } from 'react';
import { createBrowserRouter, Navigate, Outlet, useLocation } from 'react-router';
import { useSession } from '../api/session';
import { ExternalRedirect } from '../components/ExternalRedirect';
import { Loading } from '../components/Feedback';
import { Shell } from '../components/Shell';
import { ErrorPage, NotFoundPage } from '../pages/ErrorPage';
import { SignInPage } from '../pages/SignInPage';
import { useRouteFocus } from '../hooks/useRouteFocus';
import { useAppearance } from '../store/appearance';
import { useWebLibraries } from './api';
import { BookPage } from './pages/BookPage';
import { BrowsePage } from './pages/BrowsePage';
import { HomePage } from './pages/HomePage';
import { CollectionPage } from './pages/CollectionPage';
import { CollectionsPage } from './pages/CollectionsPage';
import { AuthorPage, SeriesPage } from './pages/ListingPages';
import { ReaderPage } from './readers/ReaderPage';

function Root(): ReactNode {
  useAppearance();
  useRouteFocus();
  const session = useSession();
  const libraries = useWebLibraries(session.data?.authenticated === true);
  return (
    <Shell area="library" {...(libraries.data === undefined ? {} : { libraries: libraries.data })}>
      <Outlet />
    </Shell>
  );
}

function Immersive(): ReactNode {
  useAppearance();
  useRouteFocus();
  return <Outlet />;
}

function RequireUser(): ReactNode {
  const session = useSession();
  const location = useLocation();
  if (session.isPending) {
    return <Loading />;
  }
  if (session.data?.setupRequired === true) {
    return <ExternalRedirect to="/admin/setup" />;
  }
  if (session.data?.authenticated !== true) {
    const next = `${location.pathname}${location.search}`;
    return <Navigate to={`/sign-in?next=${encodeURIComponent(next)}`} replace />;
  }
  return <Outlet />;
}

export function libraryRouter(): ReturnType<typeof createBrowserRouter> {
  return createBrowserRouter(
    [
      {
        element: <Immersive />,
        errorElement: <ErrorPage />,
        children: [
          {
            element: <RequireUser />,
            children: [{ path: 'books/:id/read', element: <ReaderPage /> }],
          },
        ],
      },
      {
        element: <Root />,
        errorElement: <ErrorPage />,
        children: [
          { path: 'sign-in', element: <SignInPage area="library" /> },
          {
            element: <RequireUser />,
            children: [
              { index: true, element: <HomePage /> },
              { path: 'browse', element: <BrowsePage /> },
              { path: 'books/:id', element: <BookPage /> },
              { path: 'series/:id', element: <SeriesPage /> },
              { path: 'authors/:id', element: <AuthorPage /> },
              { path: 'collections', element: <CollectionsPage /> },
              { path: 'collections/:id', element: <CollectionPage /> },
              { path: '*', element: <NotFoundPage /> },
            ],
          },
        ],
      },
    ],
    { basename: '/library' },
  );
}
