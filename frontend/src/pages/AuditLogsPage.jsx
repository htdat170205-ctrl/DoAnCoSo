import { useEffect, useState } from 'react';
import { Input, Table, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination } from '../api/client';

const { Title } = Typography;

export default function AuditLogsPage() {
  const [logs, setLogs] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    setLoading(true);
    client.get('/users/audit-logs', {
      params: { search: appliedSearch || undefined, page, pageSize },
    })
      .then((res) => {
        setLogs(res.data.items);
        setTotalCount(res.data.totalCount);
      })
      .finally(() => setLoading(false));
  }, [page, pageSize, appliedSearch]);

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Nhật ký kiểm toán hệ thống (Audit Logs)</Title>
        <Input.Search
          placeholder="Tìm hành động, đối tượng, người dùng..."
          value={search}
          onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
          onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
          style={{ width: 280 }}
          allowClear
        />
      </div>
      <Table
        dataSource={logs}
        rowKey="id"
        loading={loading}
        pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })}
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
