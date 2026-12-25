import PurchaseOrdersPage from './pages/PurchaseOrdersPage';
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom';
import { AuthProvider, useAuth } from './context/AuthContext';
import AppLayout from './components/AppLayout';
import LoginPage from './pages/LoginPage';
import ChangePasswordPage from './pages/ChangePasswordPage';
import DashboardPage from './pages/DashboardPage';
import ProductsPage from './pages/ProductsPage';
import CategoriesUnitsPage from './pages/CategoriesUnitsPage';
import WarehousesPage from './pages/WarehousesPage';
import PartnersPage from './pages/PartnersPage';
import StockInPage from './pages/StockInPage';
import StockOutPage from './pages/StockOutPage';
import StockTransfersPage from './pages/StockTransfersPage';
import StockReturnsPage from './pages/StockReturnsPage';
import StockReservationsPage from './pages/StockReservationsPage';
import StockAdjustmentPage from './pages/StockAdjustmentPage';
import StockCardPage from './pages/StockCardPage';
import DebtsPage from './pages/DebtsPage';
import ReplenishmentPage from './pages/ReplenishmentPage';
import ReportsPage from './pages/ReportsPage';
import UsersPage from './pages/UsersPage';
import AuditLogsPage from './pages/AuditLogsPage';

function ProtectedRoute({ children, roles }) {
  const { user, hasRole } = useAuth();
  if (!user) return <Navigate to="/login" replace />;
  if (user.mustChangePassword) return <Navigate to="/change-password" replace />;
  if (roles && !hasRole(...roles)) return <Navigate to="/" replace />;
  return children;
}

export default function App() {
  return (
    <AuthProvider>
      <BrowserRouter>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route path="/change-password" element={<ChangePasswordPage />} />
          <Route
            path="/"
            element={
              <ProtectedRoute>
                <AppLayout />
              </ProtectedRoute>
            }
          >
            <Route index element={<DashboardPage />} />
            <Route path="products" element={<ProductsPage />} />
            <Route path="categories-units" element={<CategoriesUnitsPage />} />
            <Route path="warehouses" element={<WarehousesPage />} />
            <Route path="suppliers" element={<PartnersPage type="supplier" />} />
            <Route path="customers" element={<PartnersPage type="customer" />} />
            <Route path="purchase-orders" element={<ProtectedRoute roles={['Admin', 'Warehouse']}><PurchaseOrdersPage /></ProtectedRoute>} />
            <Route path="stock-in" element={<ProtectedRoute roles={['Admin', 'Warehouse', 'Accountant']}><StockInPage /></ProtectedRoute>} />
            <Route path="stock-out" element={<ProtectedRoute roles={['Admin', 'Warehouse', 'Accountant']}><StockOutPage /></ProtectedRoute>} />
            <Route path="stock-transfers" element={<ProtectedRoute roles={['Admin', 'Warehouse']}><StockTransfersPage /></ProtectedRoute>} />
            <Route path="stock-returns" element={<ProtectedRoute roles={['Admin', 'Warehouse', 'Accountant']}><StockReturnsPage /></ProtectedRoute>} />
            <Route path="stock-reservations" element={<ProtectedRoute roles={['Admin', 'Warehouse']}><StockReservationsPage /></ProtectedRoute>} />
            <Route path="stock-adjustments" element={<ProtectedRoute roles={['Admin', 'Warehouse']}><StockAdjustmentPage /></ProtectedRoute>} />
            <Route path="stock-card" element={<StockCardPage />} />
            <Route path="debts" element={<ProtectedRoute roles={['Admin', 'Accountant']}><DebtsPage /></ProtectedRoute>} />
            <Route path="replenishment" element={<ProtectedRoute roles={['Admin', 'Warehouse']}><ReplenishmentPage /></ProtectedRoute>} />
            <Route path="reports" element={<ReportsPage />} />
            <Route path="users" element={<ProtectedRoute roles={['Admin']}><UsersPage /></ProtectedRoute>} />
            <Route path="audit-logs" element={<ProtectedRoute roles={['Admin']}><AuditLogsPage /></ProtectedRoute>} />
          </Route>
        </Routes>
      </BrowserRouter>
    </AuthProvider>
  );
}
