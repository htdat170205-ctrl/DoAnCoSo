import { useEffect, useState } from 'react';
import { Row, Col, Card, Statistic, Table, Tag, Typography, Spin } from 'antd';
import { WarningOutlined, ClockCircleOutlined } from '@ant-design/icons';
import { BarChart, Bar, XAxis, YAxis, Tooltip, Legend, ResponsiveContainer, CartesianGrid } from 'recharts';
import dayjs from 'dayjs';
import client, { formatCurrency } from '../api/client';
import { renderRemainingLifeTag } from '../utils/search';

const { Title } = Typography;

export default function DashboardPage() {
  const [data, setData] = useState(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    client.get('/reports/dashboard')
      .then((res) => setData(res.data))
      .finally(() => setLoading(false));
  }, []);

  if (loading) return <Spin size="large" />;
  if (!data) return null;

  return (
    <div>
      <Title level={4}>Tổng quan hoạt động</Title>
      <Row gutter={[16, 16]}>
        <Col xs={24} sm={12} lg={6}>
          <Card><Statistic title="Tổng doanh thu xuất kho" value={data.totalRevenue} formatter={formatCurrency} valueStyle={{ color: '#3f8600' }} /></Card>
        </Col>
        <Col xs={24} sm={12} lg={6}>
          <Card><Statistic title="Tổng giá trị nhập kho" value={data.totalImport} formatter={formatCurrency} valueStyle={{ color: '#1677ff' }} /></Card>
        </Col>
        <Col xs={24} sm={12} lg={6}>
          <Card><Statistic title="Công nợ phải thu (KH)" value={data.totalReceivable} formatter={formatCurrency} valueStyle={{ color: '#cf1322' }} /></Card>
        </Col>
        <Col xs={24} sm={12} lg={6}>
          <Card><Statistic title="Công nợ phải trả (NCC)" value={data.totalPayable} formatter={formatCurrency} valueStyle={{ color: '#fa8c16' }} /></Card>
        </Col>
      </Row>

      <Row gutter={[16, 16]} style={{ marginTop: 16 }}>
        <Col xs={24} lg={14}>
          <Card title="Biểu đồ Nhập - Xuất 6 tháng gần nhất">
            <ResponsiveContainer width="100%" height={280}>
              <BarChart data={data.monthlyChart}>
                <CartesianGrid strokeDasharray="3 3" />
                <XAxis dataKey="month" />
                <YAxis />
                <Tooltip formatter={(v) => formatCurrency(v)} />
                <Legend />
                <Bar dataKey="revenue" name="Xuất kho (Doanh thu)" fill="#52c41a" />
                <Bar dataKey="import" name="Nhập kho" fill="#1677ff" />
              </BarChart>
            </ResponsiveContainer>
          </Card>
        </Col>
        <Col xs={24} lg={10}>
          <Card title="Top 5 sản phẩm bán chạy">
            <Table
              dataSource={data.topProducts}
              rowKey="productId"
              pagination={false}
              size="small"
              columns={[
                { title: 'SKU', dataIndex: 'sku', width: 80 },
                { title: 'Sản phẩm', dataIndex: 'name' },
                { title: 'SL', dataIndex: 'totalQuantity', align: 'right' },
                { title: 'Doanh thu', dataIndex: 'totalRevenue', align: 'right', render: formatCurrency },
              ]}
            />
          </Card>
        </Col>
      </Row>

      <Row gutter={[16, 16]} style={{ marginTop: 16 }}>
        <Col xs={24} lg={12}>
          <Card
            title={<span><WarningOutlined style={{ color: '#faad14', marginRight: 8 }} />Hàng dưới mức tồn tối thiểu ({data.lowStockCount})</span>}
            extra={
              <span>
                <Tag color="red">Thu quá hạn: {data.overdueReceivableCount}</Tag>
                <Tag color="orange">Trả quá hạn: {data.overduePayableCount}</Tag>
              </span>
            }
          >
            <Table
              dataSource={data.lowStockProducts}
              rowKey="id"
              pagination={false}
              size="small"
              columns={[
                { title: 'SKU', dataIndex: 'sku', width: 80 },
                { title: 'Tên sản phẩm', dataIndex: 'name' },
                { title: 'Tồn', dataIndex: 'totalStock', align: 'right', render: (v) => <Tag color="red">{v}</Tag> },
                { title: 'Tối thiểu', dataIndex: 'minStockLevel', align: 'right' },
              ]}
            />
          </Card>
        </Col>

        <Col xs={24} lg={12}>
          <Card title={<span><ClockCircleOutlined style={{ color: '#cf1322', marginRight: 8 }} />Cảnh báo Lô sắp/đã hết hạn (&lt; 10% vòng đời) ({data.nearExpiryCount || 0})</span>}>
            <Table
              dataSource={data.nearExpiryBatches || []}
              rowKey="id"
              pagination={false}
              size="small"
              columns={[
                { title: 'Mã lô', dataIndex: 'batchCode', width: 120 },
                { title: 'Sản phẩm', dataIndex: 'productName' },
                { title: 'Kho', dataIndex: 'warehouseName', width: 95 },
                { title: 'Tồn', dataIndex: 'remainingQuantity', align: 'right', width: 65 },
                { title: 'Ngày SX', dataIndex: 'manufactureDate', width: 95, render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '-' },
                {
                  title: 'Hạn SD / Vòng đời',
                  dataIndex: 'expiryDate',
                  render: (v, r) => {
                    const tag = renderRemainingLifeTag(r.remainingLifePercent, r.isExpired);
                    return (
                      <span>
                        <div>{dayjs(v).format('DD/MM/YYYY')}</div>
                        {tag
                          ? <Tag color={tag.color}>{tag.text}</Tag>
                          : <Tag color={r.isExpired ? 'red' : 'orange'}>{r.isExpired ? 'Hết hạn' : 'Cận date'}</Tag>}
                      </span>
                    );
                  },
                },
              ]}
            />
          </Card>
        </Col>
      </Row>
    </div>
  );
}
