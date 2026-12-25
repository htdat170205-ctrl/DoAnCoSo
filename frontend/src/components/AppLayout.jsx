import { useState } from 'react';
import { Layout, Menu, Button, Dropdown, Modal, Form, Input, message, Tag } from 'antd';
import {
  DashboardOutlined,
  AppstoreOutlined,
  ShopOutlined,
  ImportOutlined,
  ExportOutlined,
  AuditOutlined,
  HistoryOutlined,
  DollarOutlined,
  BarChartOutlined,
  UserOutlined,
  LogoutOutlined,
  KeyOutlined,
  TeamOutlined,
} from '@ant-design/icons';
import { Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import client from '../api/client';

const { Header, Sider, Content } = Layout;

const roleLabels = {
  Admin: { text: 'Quản trị viên', color: 'red' },
  Warehouse: { text: 'Thủ kho', color: 'blue' },
  Accountant: { text: 'Kế toán', color: 'green' },
};

export default function AppLayout() {
  const { user, logout, updateAuth, hasRole } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [collapsed, setCollapsed] = useState(false);
  const [pwdModalOpen, setPwdModalOpen] = useState(false);
  const [form] = Form.useForm();

  const menuItems = [
    { key: '/', icon: <DashboardOutlined />, label: 'Tổng quan' },
    {
      key: 'catalog',
      icon: <AppstoreOutlined />,
      label: 'Danh mục',
      children: [
        { key: '/products', label: 'Sản phẩm & Tồn kho' },
        { key: '/categories-units', label: 'Loại SP & Đơn vị tính' },
        { key: '/warehouses', icon: <ShopOutlined />, label: 'Kho hàng' },
        { key: '/suppliers', label: 'Nhà cung cấp' },
        { key: '/customers', label: 'Khách hàng' },
      ],
    },
    ...(hasRole('Admin', 'Warehouse')
      ? [
          {
            key: 'inventory',
            icon: <ImportOutlined />,
            label: 'Quản lý kho',
            children: [
              { key: '/purchase-orders', label: 'Đơn mua hàng & Quy đổi' },
              { key: '/stock-in', icon: <ImportOutlined />, label: 'Phiếu nhập kho' },
              { key: '/stock-out', icon: <ExportOutlined />, label: 'Phiếu xuất kho' },
              { key: '/stock-reservations', icon: <AuditOutlined />, label: 'Đặt hàng & Giữ chỗ' },
              { key: '/stock-transfers', icon: <AuditOutlined />, label: 'Chuyển kho nội bộ' },
              { key: '/stock-returns', icon: <AuditOutlined />, label: 'Hoàn trả hàng' },
              { key: '/stock-adjustments', icon: <AuditOutlined />, label: 'Kiểm kê & Điều chỉnh' },
              { key: '/replenishment', icon: <BarChartOutlined />, label: 'Dự báo & Gợi ý nhập (ROP)' },
              { key: '/stock-card', icon: <HistoryOutlined />, label: 'Thẻ kho (Biến động)' },
            ],
          },
        ]
      : [
          { key: '/stock-in', icon: <ImportOutlined />, label: 'Phiếu nhập kho' },
          { key: '/stock-out', icon: <ExportOutlined />, label: 'Phiếu xuất kho' },
          { key: '/stock-returns', icon: <AuditOutlined />, label: 'Hoàn trả & Hoàn tiền' },
          { key: '/stock-card', icon: <HistoryOutlined />, label: 'Thẻ kho (Biến động)' },
        ]),
    ...(hasRole('Admin', 'Accountant')
      ? [{ key: '/debts', icon: <DollarOutlined />, label: 'Quản lý công nợ' }]
      : []),
    { key: '/reports', icon: <BarChartOutlined />, label: 'Báo cáo & Xuất file' },
    ...(hasRole('Admin')
      ? [
          { key: '/users', icon: <TeamOutlined />, label: 'Người dùng & Phân quyền' },
          { key: '/audit-logs', icon: <HistoryOutlined />, label: 'Nhật ký kiểm toán' },
        ]
      : []),
  ];

  const handleChangePassword = async (values) => {
    try {
      const { data } = await client.post('/auth/change-password', values);
      if (data?.token && data?.user) {
        updateAuth(data.token, data.user);
      }
      message.success('Đổi mật khẩu thành công!');
      setPwdModalOpen(false);
      form.resetFields();
    } catch (err) {
      message.error(err.response?.data?.message || 'Đổi mật khẩu thất bại.');
    }
  };

  const userMenu = {
    items: [
      { key: 'pwd', icon: <KeyOutlined />, label: 'Đổi mật khẩu', onClick: () => setPwdModalOpen(true) },
      { type: 'divider' },
      { key: 'logout', icon: <LogoutOutlined />, label: 'Đăng xuất', danger: true, onClick: () => { logout(); navigate('/login'); } },
    ],
  };

  const roleInfo = roleLabels[user?.role] || { text: user?.role, color: 'default' };

  return (
    <Layout style={{ minHeight: '100vh' }}>
      <Sider collapsible collapsed={collapsed} onCollapse={setCollapsed} width={240}>
        <div style={{ height: 56, display: 'flex', alignItems: 'center', justifyContent: 'center', color: '#fff', fontWeight: 700, fontSize: collapsed ? 14 : 16 }}>
          {collapsed ? 'KHO' : 'QUẢN LÝ KHO & NỢ'}
        </div>
        <Menu
          theme="dark"
          mode="inline"
          selectedKeys={[location.pathname]}
          defaultOpenKeys={['catalog', 'inventory']}
          items={menuItems}
          onClick={({ key }) => {
            if (key.startsWith('/')) navigate(key);
          }}
        />
      </Sider>
      <Layout>
        <Header style={{ background: '#fff', padding: '0 24px', display: 'flex', justifyContent: 'space-between', alignItems: 'center', borderBottom: '1px solid #f0f0f0' }}>
          <div style={{ fontWeight: 600, fontSize: 16 }}>Hệ thống Quản lý Kho hàng & Công nợ</div>
          <Dropdown menu={userMenu}>
            <Button type="text" icon={<UserOutlined />}>
              {user?.fullName} <Tag color={roleInfo.color} style={{ marginLeft: 8 }}>{roleInfo.text}</Tag>
            </Button>
          </Dropdown>
        </Header>
        <Content style={{ margin: 16, padding: 20, background: '#fff', borderRadius: 8 }}>
          <Outlet />
        </Content>
      </Layout>

      <Modal
        title="Đổi mật khẩu"
        open={pwdModalOpen}
        onCancel={() => setPwdModalOpen(false)}
        onOk={() => form.submit()}
        okText="Lưu mật khẩu"
        cancelText="Hủy"
      >
        <Form form={form} layout="vertical" onFinish={handleChangePassword}>
          <Form.Item name="currentPassword" label="Mật khẩu hiện tại" rules={[{ required: true, message: 'Vui lòng nhập mật khẩu hiện tại' }]}>
            <Input.Password />
          </Form.Item>
          <Form.Item name="newPassword" label="Mật khẩu mới" rules={[{ required: true, min: 6, message: 'Tối thiểu 6 ký tự' }]}>
            <Input.Password />
          </Form.Item>
        </Form>
      </Modal>
    </Layout>
  );
}
