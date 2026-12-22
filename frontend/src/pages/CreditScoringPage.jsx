import { useEffect, useState } from 'react';
import { Tabs, Table, Button, Tag, Progress, Drawer, Card, Row, Col, Statistic, Alert, Space, Popconfirm, message, Typography, List, Divider } from 'antd';
import { RobotOutlined, CheckOutlined, BulbOutlined, WarningOutlined } from '@ant-design/icons';
import client, { formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';

const { Title, Text } = Typography;

const gradeColors = { A: 'green', B: 'blue', C: 'orange', D: 'red' };
const actionLabels = {
  INCREASE: { color: 'green', text: 'Đề xuất Tăng' },
  KEEP: { color: 'blue', text: 'Giữ nguyên' },
  DECREASE: { color: 'orange', text: 'Đề xuất Giảm' },
  FREEZE: { color: 'red', text: 'Cảnh báo / Siết' },
};

export default function CreditScoringPage() {
  const { hasRole } = useAuth();
  const canApply = hasRole('Admin', 'Accountant');
  const [customers, setCustomers] = useState([]);
  const [suppliers, setSuppliers] = useState([]);
  const [loading, setLoading] = useState(false);
  const [drawer, setDrawer] = useState({ open: false, item: null });

  const loadData = async () => {
    setLoading(true);
    try {
      const [cRes, sRes] = await Promise.all([
        client.get('/creditscoring/customers'),
        client.get('/creditscoring/suppliers'),
      ]);
      setCustomers(cRes.data);
      setSuppliers(sRes.data);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { loadData(); }, []);

  const handleApplyLimit = async (record) => {
    try {
      const { data } = await client.post('/creditscoring/apply-limit', {
        partnerType: record.partnerType,
        partnerId: record.partnerId,
        newDebtLimit: record.suggestedDebtLimit,
        note: `AI Score ${record.reliabilityScore}/100 (${record.grade})`,
      });
      message.success(data.message);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi áp dụng hạn mức');
    }
  };

  const renderTable = (data) => (
    <Table
      dataSource={data}
      rowKey={(r) => `${r.partnerType}-${r.partnerId}`}
      loading={loading}
      columns={[
        { title: 'Mã', dataIndex: 'code', width: 85 },
        { title: 'Đối tác', dataIndex: 'name' },
        {
          title: 'Điểm uy tín (Local AI)',
          dataIndex: 'reliabilityScore',
          width: 170,
          render: (score, r) => (
            <Space>
              <Progress
                type="circle"
                percent={score}
                size={38}
                strokeColor={score >= 85 ? '#52c41a' : score >= 70 ? '#1677ff' : score >= 50 ? '#fa8c16' : '#cf1322'}
              />
              <Tag color={gradeColors[r.grade]}>Hạng {r.grade}</Tag>
            </Space>
          ),
        },
        { title: 'Đúng hạn', dataIndex: 'onTimeRate', align: 'right', render: (v) => `${v}%` },
        { title: 'Trễ hạn', dataIndex: 'overdueCount', align: 'right', render: (v) => v > 0 ? <Tag color="red">{v} phiếu</Tag> : '0' },
        { title: 'Hoàn hàng', dataIndex: 'returnRate', align: 'right', render: (v) => `${v}%` },
        { title: 'Biến động (CV)', dataIndex: 'orderVolatilityCv', align: 'right' },
        { title: 'Hạn mức hiện tại', dataIndex: 'currentDebtLimit', align: 'right', render: formatCurrency },
        {
          title: 'Hạn mức AI đề xuất',
          dataIndex: 'suggestedDebtLimit',
          align: 'right',
          render: (v, r) => {
            const act = actionLabels[r.recommendationAction] || { color: 'default', text: r.recommendationAction };
            return (
              <div>
                <div><b>{formatCurrency(v)}</b></div>
                <Tag color={act.color} style={{ marginTop: 4 }}>{act.text}</Tag>
              </div>
            );
          },
        },
        {
          title: 'Thao tác',
          width: 210,
          render: (_, r) => (
            <Space>
              <Button size="small" icon={<BulbOutlined />} onClick={() => setDrawer({ open: true, item: r })}>
                Giải thích AI
              </Button>
              {canApply && r.suggestedDebtLimit !== r.currentDebtLimit && (
                <Popconfirm
                  title={`Áp dụng hạn mức mới ${formatCurrency(r.suggestedDebtLimit)} cho ${r.name}?`}
                  onConfirm={() => handleApplyLimit(r)}
                >
                  <Button size="small" type="primary" icon={<CheckOutlined />}>Áp dụng</Button>
                </Popconfirm>
              )}
            </Space>
          ),
        },
      ]}
    />
  );

  const allPartners = [...customers, ...suppliers];
  const highGradeCount = allPartners.filter((p) => p.grade === 'A' || p.grade === 'B').length;
  const riskyCount = allPartners.filter((p) => p.grade === 'C' || p.grade === 'D').length;
  const totalCurrentLimit = customers.reduce((s, c) => s + c.currentDebtLimit, 0);
  const totalSuggestedLimit = customers.reduce((s, c) => s + c.suggestedDebtLimit, 0);

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 16 }}>
        <Title level={4} style={{ margin: 0 }}>
          <RobotOutlined style={{ marginRight: 8, color: '#1677ff' }} />
          Chấm điểm Uy tín & Hạn mức Tín dụng động (Local AI Offline)
        </Title>
      </div>

      <Row gutter={16} style={{ marginBottom: 16 }}>
        <Col xs={12} sm={6}>
          <Card size="small"><Statistic title="Đối tác uy tín (Hạng A/B)" value={highGradeCount} valueStyle={{ color: '#3f8600' }} /></Card>
        </Col>
        <Col xs={12} sm={6}>
          <Card size="small">
            <Statistic title="Đối tác cần cảnh báo (Hạng C/D)" value={riskyCount} prefix={<WarningOutlined />} valueStyle={{ color: '#cf1322' }} />
          </Card>
        </Col>
        <Col xs={12} sm={6}>
          <Card size="small"><Statistic title="Tổng hạn mức KH hiện tại" value={totalCurrentLimit} formatter={formatCurrency} /></Card>
        </Col>
        <Col xs={12} sm={6}>
          <Card size="small"><Statistic title="Tổng hạn mức AI đề xuất" value={totalSuggestedLimit} formatter={formatCurrency} valueStyle={{ color: '#1677ff' }} /></Card>
        </Col>
      </Row>

      <Tabs
        items={[
          { key: 'customers', label: `Khách hàng (${customers.length})`, children: renderTable(customers) },
          { key: 'suppliers', label: `Nhà cung cấp (${suppliers.length})`, children: renderTable(suppliers) },
        ]}
      />

      <Drawer
        title={`Phân tích Local AI: ${drawer.item?.name || ''}`}
        open={drawer.open}
        onClose={() => setDrawer({ open: false, item: null })}
        width={680}
      >
        {drawer.item && (
          <>
            <Alert
              type={drawer.item.grade === 'A' || drawer.item.grade === 'B' ? 'success' : drawer.item.grade === 'C' ? 'warning' : 'error'}
              message={`Điểm uy tín: ${drawer.item.reliabilityScore}/100 (Hạng ${drawer.item.grade})`}
              description={drawer.item.aiSummary}
              showIcon
              style={{ marginBottom: 16 }}
            />

            <Divider orientation="left">Đóng góp của từng đặc trưng (Feature Attribution)</Divider>
            <Table
              dataSource={drawer.item.contributions}
              rowKey="feature"
              size="small"
              pagination={false}
              columns={[
                { title: 'Đặc trưng hành vi', dataIndex: 'feature' },
                { title: 'Giá trị đo lường', dataIndex: 'rawValue' },
                {
                  title: 'Tác động điểm',
                  dataIndex: 'impactPoints',
                  align: 'right',
                  render: (v) => (
                    <Tag color={v >= 0 ? 'green' : 'red'}>
                      {v > 0 ? `+${v}` : v} điểm
                    </Tag>
                  ),
                },
              ]}
            />

            <Divider orientation="left">Lý do cảnh báo & Diễn giải chi tiết</Divider>
            <List
              size="small"
              bordered
              dataSource={drawer.item.reasons}
              renderItem={(item) => <List.Item><Text>• {item}</Text></List.Item>}
            />
          </>
        )}
      </Drawer>
    </div>
  );
}
