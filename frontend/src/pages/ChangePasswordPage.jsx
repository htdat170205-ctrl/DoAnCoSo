import { useState } from 'react';
import { Card, Form, Input, Button, Typography, Alert, Space, message } from 'antd';
import { LockOutlined, LogoutOutlined } from '@ant-design/icons';
import { Navigate, useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import client from '../api/client';

const { Title, Text } = Typography;

export default function ChangePasswordPage() {
  const { user, updateAuth, logout } = useAuth();
  const navigate = useNavigate();
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');

  if (!user) {
    return <Navigate to="/login" replace />;
  }

  const onFinish = async (values) => {
    setLoading(true);
    setError('');
    try {
      const { data } = await client.post('/auth/change-password', {
        currentPassword: values.currentPassword,
        newPassword: values.newPassword,
      });
      if (data.token && data.user) {
        updateAuth(data.token, data.user);
      } else {
        updateAuth(localStorage.getItem('token'), { ...user, mustChangePassword: false });
      }
      message.success('Đổi mật khẩu thành công!');
      navigate('/', { replace: true });
    } catch (err) {
      setError(err.response?.data?.message || 'Đổi mật khẩu thất bại.');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div style={{ minHeight: '100vh', display: 'flex', justifyContent: 'center', alignItems: 'center', background: '#f0f2f5', padding: 16 }}>
      <Card style={{ width: 440, boxShadow: '0 4px 16px rgba(0,0,0,0.08)' }}>
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <div style={{ textAlign: 'center' }}>
            <Title level={3} style={{ marginBottom: 4 }}>Đổi mật khẩu bắt buộc</Title>
            <Text type="secondary">
              Tài khoản <b>{user.username}</b> đang sử dụng mật khẩu tạm. Vui lòng đổi mật khẩu mới để tiếp tục.
            </Text>
          </div>
          {error && <Alert type="error" message={error} showIcon />}
          <Form layout="vertical" onFinish={onFinish}>
            <Form.Item
              name="currentPassword"
              label="Mật khẩu tạm (hiện tại)"
              rules={[{ required: true, message: 'Nhập mật khẩu hiện tại' }]}
            >
              <Input.Password prefix={<LockOutlined />} placeholder="Nhập mật khẩu tạm" size="large" />
            </Form.Item>
            <Form.Item
              name="newPassword"
              label="Mật khẩu mới"
              rules={[
                { required: true, message: 'Nhập mật khẩu mới' },
                { min: 6, message: 'Mật khẩu mới phải có ít nhất 6 ký tự' },
              ]}
            >
              <Input.Password prefix={<LockOutlined />} placeholder="Tối thiểu 6 ký tự" size="large" />
            </Form.Item>
            <Form.Item
              name="confirmPassword"
              label="Xác nhận mật khẩu mới"
              dependencies={['newPassword']}
              rules={[
                { required: true, message: 'Xác nhận lại mật khẩu mới' },
                ({ getFieldValue }) => ({
                  validator(_, value) {
                    if (!value || getFieldValue('newPassword') === value) {
                      return Promise.resolve();
                    }
                    return Promise.reject(new Error('Mật khẩu xác nhận không khớp'));
                  },
                }),
              ]}
            >
              <Input.Password prefix={<LockOutlined />} placeholder="Nhập lại mật khẩu mới" size="large" />
            </Form.Item>
            <Button type="primary" htmlType="submit" loading={loading} block size="large">
              Đổi mật khẩu và tiếp tục
            </Button>
          </Form>
          <Button
            type="text"
            danger
            icon={<LogoutOutlined />}
            block
            onClick={() => {
              logout();
              navigate('/login', { replace: true });
            }}
          >
            Đăng xuất
          </Button>
        </Space>
      </Card>
    </div>
  );
}
