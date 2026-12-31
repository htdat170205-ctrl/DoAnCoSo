import { useState } from 'react';
import { Card, Form, Input, Button, Typography, Alert, Space } from 'antd';
import { UserOutlined, LockOutlined } from '@ant-design/icons';
import { useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';

const { Title, Text } = Typography;

export default function LoginPage() {
  const { login } = useAuth();
  const navigate = useNavigate();
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');

  const onFinish = async (values) => {
    setLoading(true);
    setError('');
    try {
      const loggedInUser = await login(values.username, values.password);
      if (loggedInUser?.mustChangePassword) {
        navigate('/change-password', { replace: true });
      } else {
        navigate('/', { replace: true });
      }
    } catch (err) {
      setError(err.response?.data?.message || 'Đăng nhập thất bại.');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div style={{ minHeight: '100vh', display: 'flex', justifyContent: 'center', alignItems: 'center', background: '#f0f2f5', padding: 16 }}>
      <Card style={{ width: 420, boxShadow: '0 4px 16px rgba(0,0,0,0.08)' }}>
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <div style={{ textAlign: 'center' }}>
            <Title level={3} style={{ marginBottom: 4 }}>Quản Lý Kho & Công Nợ</Title>
            <Text type="secondary">Đăng nhập để tiếp tục</Text>
          </div>
          {error && <Alert type="error" message={error} showIcon />}
          <Form layout="vertical" onFinish={onFinish}>
            <Form.Item name="username" label="Tên đăng nhập" rules={[{ required: true, message: 'Nhập tên đăng nhập' }]}>
              <Input prefix={<UserOutlined />} placeholder="admin / thukho / ketoan" size="large" />
            </Form.Item>
            <Form.Item name="password" label="Mật khẩu" rules={[{ required: true, message: 'Nhập mật khẩu' }]}>
              <Input.Password prefix={<LockOutlined />} placeholder="Mật khẩu" size="large" />
            </Form.Item>
            <Button type="primary" htmlType="submit" loading={loading} block size="large">
              Đăng nhập
            </Button>
          </Form>
          <Alert
            type="info"
            message="Tài khoản mẫu"
            description={
              <div style={{ fontSize: 12 }}>
                <div>Admin 1: <b>admin</b> / <b>Admin@123</b></div>
                <div>Admin 2 (duyệt 4 mắt): <b>admin2</b> / <b>Admin@123</b></div>
                <div>Thủ kho: <b>thukho</b> / <b>User@123</b></div>
                <div>Kế toán: <b>ketoan</b> / <b>User@123</b></div>
              </div>
            }
          />
        </Space>
      </Card>
    </div>
  );
}
