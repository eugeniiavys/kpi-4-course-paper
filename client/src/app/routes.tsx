import { Navigate, type RouteObject } from 'react-router'
import { RequireAuth } from '@/features/auth/RequireAuth'
import { HomePage } from '@/features/home/HomePage'
import { AppLayout } from '@/shared/layout/AppLayout'
import { NotFoundPage } from './NotFoundPage'

/**
 * Дерево маршрутів застосунку (spec §6). Нові сторінки додаються як дочірні маршрути layout'а;
 * важкі сторінки (з Leaflet) вантажаться окремими чанками.
 */
export const routes: RouteObject[] = [
  {
    element: <AppLayout />,
    children: [
      { index: true, element: <HomePage /> },
      { path: 'plan', lazy: () => import('@/features/plan/PlanPage').then((m) => ({ Component: m.PlanPage })) },
      { path: 'plan/results', lazy: () => import('@/features/plan/ResultsPage').then((m) => ({ Component: m.ResultsPage })) },
      { path: 'scenarios/:id', lazy: () => import('@/features/scenarios/ScenarioPage').then((m) => ({ Component: m.ScenarioPage })) },
      { path: 'login', lazy: () => import('@/features/auth/LoginPage').then((m) => ({ Component: m.LoginPage })) },
      { path: 'register', lazy: () => import('@/features/auth/RegisterPage').then((m) => ({ Component: m.RegisterPage })) },
      {
        path: 'me/scenarios',
        lazy: () =>
          import('@/features/scenarios/MyScenariosPage').then((m) => ({
            Component: () => (
              <RequireAuth>
                <m.MyScenariosPage />
              </RequireAuth>
            ),
          })),
      },
      {
        path: 'profile',
        lazy: () =>
          import('@/features/profile/ProfilePage').then((m) => ({
            Component: () => (
              <RequireAuth>
                <m.ProfilePage />
              </RequireAuth>
            ),
          })),
      },
      {
        path: 'admin',
        lazy: () =>
          import('@/features/admin/AdminLayout').then((m) => ({
            Component: () => (
              <RequireAuth>
                <m.AdminLayout />
              </RequireAuth>
            ),
          })),
        children: [
          { index: true, element: <Navigate to="locations" replace /> },
          { path: 'locations', lazy: () => import('@/features/admin/AdminLocationsPage').then((m) => ({ Component: m.AdminLocationsPage })) },
          { path: 'locations/new', lazy: () => import('@/features/admin/AdminLocationEditPage').then((m) => ({ Component: m.AdminLocationEditPage })) },
          { path: 'locations/:id', lazy: () => import('@/features/admin/AdminLocationEditPage').then((m) => ({ Component: m.AdminLocationEditPage })) },
          { path: 'events', lazy: () => import('@/features/admin/AdminEventsPage').then((m) => ({ Component: m.AdminEventsPage })) },
          { path: 'scenarios', lazy: () => import('@/features/admin/AdminScenariosPage').then((m) => ({ Component: m.AdminScenariosPage })) },
          { path: 'users', lazy: () => import('@/features/admin/AdminUsersPage').then((m) => ({ Component: m.AdminUsersPage })) },
          { path: 'sources', lazy: () => import('@/features/admin/AdminSourcesPage').then((m) => ({ Component: m.AdminSourcesPage })) },
          { path: 'metrics', lazy: () => import('@/features/admin/AdminMetricsPage').then((m) => ({ Component: m.AdminMetricsPage })) },
        ],
      },
      { path: 'catalog', lazy: () => import('@/features/catalog/CatalogPage').then((m) => ({ Component: m.CatalogPage })) },
      // Опубліковані сценарії — вкладка каталогу; старе посилання лишається робочим.
      { path: 'published', element: <Navigate to="/catalog?tab=scenarios" replace /> },
      { path: 'p/:slug', lazy: () => import('@/features/scenarios/PublicScenarioPage').then((m) => ({ Component: m.PublicScenarioPage })) },
      { path: 'locations/:id', lazy: () => import('@/features/locations/LocationPage').then((m) => ({ Component: m.LocationPage })) },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
]
