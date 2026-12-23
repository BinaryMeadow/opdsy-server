import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { Suspense, useEffect } from 'react';
import { lazyNamed } from './components/lazyNamed';
import { createBrowserRouter, Navigate, Outlet, RouterProvider, useLocation } from 'react-router';
import { ApiError, onUnauthorised } from './api/client';
import { isAdmin, sessionKey, useSession } from './api/session';
import { Loading } from './components/Feedback';
import { Shell } from './components/Shell';
import { ErrorPage, NotFoundPage } from './pages/ErrorPage';
import { SignInPage } from './pages/SignInPage';
import { libraryRouter } from './library/routes';
import { useRouteFocus } from './hooks/useRouteFocus';
import { useAppearance } from './store/appearance';

const AboutPage = lazyNamed(async () => (await import('./pages/AboutPage')).AboutPage);

const DashboardPage = lazyNamed(async () => (await import('./pages/DashboardPage')).DashboardPage);

const DataPage = lazyNamed(async () => (await import('./pages/DataPage')).DataPage);

const HealthPage = lazyNamed(async () => (await import('./pages/HealthPage')).HealthPage);

const LibrariesPage = lazyNamed(async () => (await import('./pages/LibrariesPage')).LibrariesPage);

const LibraryPage = lazyNamed(async () => (await import('./pages/LibraryPage')).LibraryPage);

const LogsPage = lazyNamed(async () => (await import('./pages/LogsPage')).LogsPage);

const OrganisationPage = lazyNamed(
  async () => (await import('./pages/OrganisationPage')).OrganisationPage,
);

const PublicationPage = lazyNamed(
  async () => (await import('./pages/PublicationPage')).PublicationPage,
);

const PublicationsPage = lazyNamed(
  async () => (await import('./pages/PublicationsPage')).PublicationsPage,
);

const ScansPage = lazyNamed(async () => (await import('./pages/ScansPage')).ScansPage);

const SettingsPage = lazyNamed(async () => (await import('./pages/SettingsPage')).SettingsPage);

const VersionPage = lazyNamed(async () => (await import('./pages/VersionPage')).VersionPage);

const SetupPage = lazyNamed(async () => (await import('./pages/SetupPage')).SetupPage);

const UserPage = lazyNamed(async () => (await import('./pages/UserPage')).UserPage);

const UsersPage = lazyNamed(async () => (await import('./pages/UsersPage')).UsersPage);

const DuplicatesPage = lazyNamed(
  async () => (await import('./pages/DuplicatesPage')).DuplicatesPage,
);

const MetadataSuggestionsPage = lazyNamed(
  async () => (await import('./pages/MetadataSuggestionsPage')).MetadataSuggestionsPage,
);

const UploadsPage = lazyNamed(async () => (await import('./pages/UploadsPage')).UploadsPage);

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: (failureCount, error) =>
        !(error instanceof ApiError && error.status < 500) && failureCount < 2,
      refetchOnWindowFocus: false,
    },
  },
});

onUnauthorised(() => {
  void queryClient.invalidateQueries({ queryKey: sessionKey });
});

function Root(): ReactNode {
  useAppearance();
  useRouteFocus();
  return (
    <Shell>
      <Suspense fallback={<Loading />}>
        <Outlet />
      </Suspense>
    </Shell>
  );
}

/** Collections moved to the web library; send old admin bookmarks there. */
function LibraryCollections(): ReactNode {
  const location = useLocation();
  useEffect(() => {
    window.location.replace(`/library${location.pathname}`);
  }, [location.pathname]);
  return <Loading />;
}

function RequireAdmin(): ReactNode {
  const session = useSession();
  const location = useLocation();
  if (session.isPending) {
    return <Loading />;
  }
  if (session.data?.setupRequired === true) {
    return <Navigate to="/setup" replace />;
  }
  if (!isAdmin(session.data)) {
    const next = `${location.pathname}${location.search}`;
    return <Navigate to={`/sign-in?next=${encodeURIComponent(next)}`} replace />;
  }
  return <Outlet />;
}

function adminRoutes(): ReturnType<typeof createBrowserRouter> {
  return createBrowserRouter(
    [
      {
        element: <Root />,
        errorElement: <ErrorPage />,
        children: [
          { path: 'sign-in', element: <SignInPage area="admin" /> },
          { path: 'setup', element: <SetupPage /> },
          {
            element: <RequireAdmin />,
            children: [
              { index: true, element: <DashboardPage /> },
              { path: 'libraries', element: <LibrariesPage /> },
              { path: 'libraries/new', element: <LibraryPage /> },
              { path: 'libraries/:id', element: <LibraryPage /> },
              { path: 'organisation', element: <OrganisationPage /> },
              { path: 'publications', element: <PublicationsPage /> },
              { path: 'publications/:id', element: <PublicationPage /> },
              { path: 'scans', element: <ScansPage /> },
              { path: 'users', element: <UsersPage /> },
              { path: 'users/:id', element: <UserPage /> },
              { path: 'health', element: <HealthPage /> },
              { path: 'logs', element: <LogsPage /> },
              { path: 'data', element: <DataPage /> },
              { path: 'settings', element: <SettingsPage /> },
              { path: 'collections', element: <LibraryCollections /> },
              { path: 'collections/:id', element: <LibraryCollections /> },
              { path: 'uploads', element: <UploadsPage /> },
              { path: 'duplicates', element: <DuplicatesPage /> },
              { path: 'metadata', element: <MetadataSuggestionsPage /> },
              { path: 'version', element: <VersionPage /> },
              { path: 'about', element: <AboutPage /> },
              { path: '*', element: <NotFoundPage /> },
            ],
          },
        ],
      },
    ],
    { basename: '/admin' },
  );
}

const router = window.location.pathname.startsWith('/library') ? libraryRouter() : adminRoutes();

export function App(): ReactNode {
  return (
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  );
}
