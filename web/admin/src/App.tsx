import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { createBrowserRouter, Navigate, Outlet, RouterProvider, useLocation } from 'react-router';
import { ApiError, onUnauthorised } from './api/client';
import { isAdmin, sessionKey, useSession } from './api/session';
import { Loading } from './components/Feedback';
import { Shell } from './components/Shell';
import { AboutPage } from './pages/AboutPage';
import { DashboardPage } from './pages/DashboardPage';
import { DataPage } from './pages/DataPage';
import { ErrorPage, NotFoundPage } from './pages/ErrorPage';
import { HealthPage } from './pages/HealthPage';
import { LibrariesPage } from './pages/LibrariesPage';
import { LibraryPage } from './pages/LibraryPage';
import { LogsPage } from './pages/LogsPage';
import { OrganisationPage } from './pages/OrganisationPage';
import { PublicationPage } from './pages/PublicationPage';
import { PublicationsPage } from './pages/PublicationsPage';
import { ScansPage } from './pages/ScansPage';
import { SettingsPage } from './pages/SettingsPage';
import { SetupPage } from './pages/SetupPage';
import { SignInPage } from './pages/SignInPage';
import { UserPage } from './pages/UserPage';
import { UsersPage } from './pages/UsersPage';
import { CollectionAdminPage } from './pages/CollectionAdminPage';
import { CollectionsAdminPage } from './pages/CollectionsAdminPage';
import { DuplicatesPage } from './pages/DuplicatesPage';
import { MetadataSuggestionsPage } from './pages/MetadataSuggestionsPage';
import { UploadsPage } from './pages/UploadsPage';
import { libraryRouter } from './library/routes';
import { useAppearance } from './store/appearance';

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
  return (
    <Shell>
      <Outlet />
    </Shell>
  );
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
              { path: 'collections', element: <CollectionsAdminPage /> },
              { path: 'collections/:id', element: <CollectionAdminPage /> },
              { path: 'uploads', element: <UploadsPage /> },
              { path: 'duplicates', element: <DuplicatesPage /> },
              { path: 'metadata', element: <MetadataSuggestionsPage /> },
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
