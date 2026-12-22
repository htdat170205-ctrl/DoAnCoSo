import { useEffect, useState } from 'react';
import { Table, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import client from '../api/client';

const { Title } = Typography;

export default function AuditLogsPage() {
  const [logs, setLogs] = useState([]);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    setLoading(true);
    client.get('/users/audit-logs')
      .then((res) => setLogs(res.data))
      .finally(() => setLoading(false));
  }, []);

  return (
    <div>
      <Title level={4}>Nhật ký kiểm toán hệ thống (Audit Logs)</Title>
      <Table
        dataSource={logs}
        rowKey="id"
        loading={loading}
        columns={[
          { title: 'Thời gian', dataIndex: 'createdAt', width: 155, render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm:ss') },
          { title: 'Người thực hiện', dataIndex: 'fullName', width: 170, render: (v, r) => `${v} (${r.username})` },
          { title: 'Hành động', dataIndex: 'action', width: 130, render: (a) => <Tag color="blue">{a}</Tag> },
          { title: 'Đối tượng', dataIndex: 'entityType', width: 140 },
          { title: 'Mã chứng từ / Kỳ', dataIndex: 'entityId', width: 160 },
          { title: 'Chi tiết', dataIndex: 'details' },
          { title: 'IP', dataIndex: 'ipAddress', width: 120 },
        ]}
      />
    </div>
  );
}
