import { useEffect, useState } from 'react';
import { Card, Row, Col, Statistic, Table, Tag, Select, InputNumber, Button, Space, Drawer, Modal, Form, Input, DatePicker, Alert, Descriptions, message, Typography } from 'antd';
import { LineChartOutlined, ShoppingCartOutlined, CalculatorOutlined, WarningOutlined, CheckCircleOutlined } from '@ant-design/icons';
import client, { formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { SEARCHABLE_SELECT_PROPS } from '../utils/search';

const { Title } = Typography;

const statusMap = {
  CRITICAL: { color: 'red', text: 'Cần nhập gấp' },
  REORDER: { color: 'orange', text: 'Đến điểm đặt (ROP)' },
  OK: { color: 'green', text: 'An toàn' },
  NO_DEMAND: { color: 'default', text: 'Chưa có xuất' },
};

export default function ReplenishmentPage() {
  const { hasRole } = useAuth();
  const canCreateStockIn = hasRole('Admin', 'Warehouse');

  const [warehouses, setWarehouses] = useState([]);
  const [suppliers, setSuppliers] = useState([]);
  const [warehouseId, setWarehouseId] = useState(null);
  const [lookbackDays, setLookbackDays] = useState(90);
  const [leadTimeDays, setLeadTimeDays] = useState(5);
  const [serviceLevel, setServiceLevel] = useState(0.95);
  const [data, setData] = useState({ summary: {}, suggestions: [] });
  const [loading, setLoading] = useState(false);

  const [detailDrawer, setDetailDrawer] = useState({ open: false, item: null });
  const [stockInModal, setStockInModal] = useState({ open: false, item: null });
  const [form] = Form.useForm();

  useEffect(() => {
    Promise.all([client.get('/warehouses/options'), client.get('/suppliers/options')]).then(([w, s]) => {
      setWarehouses(w.data);
      setSuppliers(s.data);
    });
  }, []);

  const loadSuggestions = async () => {
    setLoading(true);
    try {
      const res = await client.get('/replenishment/suggestions', {
        params: {
          warehouseId: warehouseId || undefined,
          lookbackDays,
          leadTimeDays,
          serviceLevel,
        },
      });
      setData(res.data);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadSuggestions();
  }, [warehouseId, lookbackDays, leadTimeDays, serviceLevel]);

  const openQuickStockIn = (item) => {
    setStockInModal({ open: true, item });
    form.resetFields();
    form.setFieldsValue({
      warehouseId: warehouseId || warehouses[0]?.id,
      supplierId: item.suggestedSupplierId || suppliers[0]?.id,
      barcode: `${item.sku}-${Date.now().toString().slice(-4)}`,
      quantity: item.suggestedOrderQty > 0 ? item.suggestedOrderQty : item.eoqQuantity || 10,
      importPrice: item.lastImportPrice,
      salePrice: item.lastSalePrice,
      paidAmount: 0,
      note: `Nhập bổ sung theo gợi ý ROP/EOQ (${item.sku})`,
    });
  };

  const handleQuickStockIn = async (values) => {
    try {
      const item = stockInModal.item;
      await client.post('/stockins', {
        warehouseId: values.warehouseId,
        supplierId: values.supplierId,
        paidAmount: values.paidAmount || 0,
        note: values.note,
        details: [{
          productId: item.productId,
          barcode: values.barcode,
          quantity: values.quantity,
          importPrice: values.importPrice,
          salePrice: values.salePrice,
          manufactureDate: values.manufactureDate ? values.manufactureDate.toISOString() : null,
          expiryDate: values.expiryDate ? values.expiryDate.toISOString() : null,
        }],
      });
      message.success(`Đã tạo phiếu nhập kho bổ sung cho ${item.name}!`);
      setStockInModal({ open: false, item: null });
      loadSuggestions();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi tạo phiếu nhập nhanh');
    }
  };

  const { summary = {}, suggestions = [] } = data;

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 16, flexWrap: 'wrap', gap: 12 }}>
        <Title level={4} style={{ margin: 0 }}>
          <LineChartOutlined style={{ marginRight: 8, color: '#1677ff' }} />
          Dự báo hết hàng & Gợi ý nhập kho tối ưu (EWMA / ROP / EOQ)
        </Title>
        <Space wrap>
          <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Tất cả kho" allowClear style={{ width: 170 }} value={warehouseId} onChange={setWarehouseId}
            options={warehouses.map((w) => ({ value: w.id, label: w.name }))} />
          <Select {...SEARCHABLE_SELECT_PROPS} style={{ width: 140 }} value={lookbackDays} onChange={setLookbackDays}
            options={[
              { value: 30, label: 'Lịch sử 30 ngày' },
              { value: 60, label: 'Lịch sử 60 ngày' },
              { value: 90, label: 'Lịch sử 90 ngày' },
            ]} />
          <Space>
            <span>Lead Time:</span>
            <InputNumber min={1} max={60} value={leadTimeDays} onChange={(v) => setLeadTimeDays(v || 5)} addonAfter="ngày" style={{ width: 115 }} />
          </Space>
          <Select {...SEARCHABLE_SELECT_PROPS} style={{ width: 145 }} value={serviceLevel} onChange={setServiceLevel}
            options={[
              { value: 0.90, label: 'Phục vụ 90%' },
              { value: 0.95, label: 'Phục vụ 95%' },
              { value: 0.99, label: 'Phục vụ 99%' },
            ]} />
        </Space>
      </div>

      <Row gutter={16} style={{ marginBottom: 16 }}>
        <Col xs={12} sm={6}>
          <Card size="small">
            <Statistic title="Cần nhập gấp (Critical)" value={summary.criticalCount || 0} prefix={<WarningOutlined />} valueStyle={{ color: '#cf1322' }} />
          </Card>
        </Col>
        <Col xs={12} sm={6}>
          <Card size="small">
            <Statistic title="Đến điểm đặt hàng (ROP)" value={summary.reorderCount || 0} valueStyle={{ color: '#fa8c16' }} />
          </Card>
        </Col>
        <Col xs={12} sm={6}>
          <Card size="small">
            <Statistic title="Tồn kho an toàn" value={summary.okCount || 0} prefix={<CheckCircleOutlined />} valueStyle={{ color: '#3f8600' }} />
          </Card>
        </Col>
        <Col xs={12} sm={6}>
          <Card size="small">
            <Statistic title="Tổng vốn dự kiến nhập" value={summary.totalSuggestedValue || 0} formatter={formatCurrency} valueStyle={{ color: '#1677ff' }} />
          </Card>
        </Col>
      </Row>

      <Table
        dataSource={suggestions}
        rowKey="productId"
        loading={loading}
        columns={[
          { title: 'SKU', dataIndex: 'sku', width: 85 },
          { title: 'Sản phẩm', dataIndex: 'name' },
          {
            title: 'Trạng thái',
            dataIndex: 'status',
            width: 145,
            render: (s) => {
              const info = statusMap[s] || { color: 'default', text: s };
              return <Tag color={info.color}>{info.text}</Tag>;
            },
          },
          { title: 'Tồn khả dụng', dataIndex: 'availableStock', align: 'right', render: (v, r) => <b>{v} {r.unitName}</b> },
          { title: 'Xuất/ngày (EWMA)', dataIndex: 'ewmaDailyDemand', align: 'right' },
          { title: 'Tồn an toàn (SS)', dataIndex: 'safetyStock', align: 'right' },
          { title: 'Điểm đặt (ROP)', dataIndex: 'reorderPoint', align: 'right', render: (v) => <Tag color="blue">{v}</Tag> },
          {
            title: 'Còn đủ bán',
            dataIndex: 'daysUntilStockout',
            align: 'right',
            render: (d) => d === null ? '-' : <Tag color={d <= leadTimeDays ? 'red' : d <= leadTimeDays * 2 ? 'orange' : 'green'}>{d} ngày</Tag>,
          },
          {
            title: 'Gợi ý nhập (EOQ)',
            dataIndex: 'suggestedOrderQty',
            align: 'right',
            render: (v, r) => v > 0 ? <b style={{ color: '#cf1322' }}>{v} {r.unitName}</b> : '-',
          },
          {
            title: 'Thao tác',
            width: 215,
            render: (_, r) => (
              <Space>
                <Button size="small" icon={<CalculatorOutlined />} onClick={() => setDetailDrawer({ open: true, item: r })}>
                  Công thức
                </Button>
                {canCreateStockIn && (r.status === 'CRITICAL' || r.status === 'REORDER') && (
                  <Button size="small" type="primary" icon={<ShoppingCartOutlined />} onClick={() => openQuickStockIn(r)}>
                    Nhập ngay
                  </Button>
                )}
              </Space>
            ),
          },
        ]}
      />

      <Drawer
        title={`Chi tiết tính toán ROP / EOQ: ${detailDrawer.item?.name || ''}`}
        open={detailDrawer.open}
        onClose={() => setDetailDrawer({ open: false, item: null })}
        width={640}
      >
        {detailDrawer.item && (
          <>
            <Alert
              type={detailDrawer.item.status === 'CRITICAL' ? 'error' : detailDrawer.item.status === 'REORDER' ? 'warning' : 'info'}
              message={detailDrawer.item.explanation}
              showIcon
              style={{ marginBottom: 16 }}
            />
            <Descriptions bordered column={1} size="small">
              <Descriptions.Item label="Nhu cầu TB ngày (Simple Avg)">{detailDrawer.item.avgDailyDemand} {detailDrawer.item.unitName}/ngày</Descriptions.Item>
              <Descriptions.Item label="Nhu cầu dự báo (EWMA α=0.3)">{detailDrawer.item.ewmaDailyDemand} {detailDrawer.item.unitName}/ngày</Descriptions.Item>
              <Descriptions.Item label="Độ lệch chuẩn nhu cầu (σ)">{detailDrawer.item.dailyDemandStdDev}</Descriptions.Item>
              <Descriptions.Item label="Tồn kho an toàn (SS = Z × σ × √L)">{detailDrawer.item.safetyStock} {detailDrawer.item.unitName}</Descriptions.Item>
              <Descriptions.Item label="Điểm đặt hàng lại (ROP = D×L + SS)"><b>{detailDrawer.item.reorderPoint} {detailDrawer.item.unitName}</b></Descriptions.Item>
              <Descriptions.Item label="Lượng đặt hàng tối ưu (EOQ)"><b>{detailDrawer.item.eoqQuantity} {detailDrawer.item.unitName}</b></Descriptions.Item>
              <Descriptions.Item label="Tồn khả dụng / Đang giữ chỗ">{detailDrawer.item.availableStock} / {detailDrawer.item.reservedStock} {detailDrawer.item.unitName}</Descriptions.Item>
              <Descriptions.Item label="NCC nhập gần nhất">{detailDrawer.item.suggestedSupplierName || 'Chưa có'}</Descriptions.Item>
              <Descriptions.Item label="Giá nhập gần nhất">{formatCurrency(detailDrawer.item.lastImportPrice)}</Descriptions.Item>
              <Descriptions.Item label="Giá trị đơn hàng gợi ý"><b>{formatCurrency(detailDrawer.item.estimatedOrderValue)}</b></Descriptions.Item>
            </Descriptions>
          </>
        )}
      </Drawer>

      <Modal
        title={`Tạo nhanh Phiếu nhập bổ sung: ${stockInModal.item?.name || ''}`}
        open={stockInModal.open}
        onCancel={() => setStockInModal({ open: false, item: null })}
        onOk={() => form.submit()}
        okText="Tạo phiếu nhập kho"
        cancelText="Hủy"
      >
        <Form form={form} layout="vertical" onFinish={handleQuickStockIn}>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="warehouseId" label="Kho nhập" rules={[{ required: true }]} style={{ width: 220 }}>
              <Select {...SEARCHABLE_SELECT_PROPS} options={warehouses.map((w) => ({ value: w.id, label: w.name }))} />
            </Form.Item>
            <Form.Item name="supplierId" label="Nhà cung cấp" rules={[{ required: true }]} style={{ width: 230 }}>
              <Select {...SEARCHABLE_SELECT_PROPS} options={suppliers.map((s) => ({ value: s.id, label: s.name }))} />
            </Form.Item>
          </Space>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="barcode" label="Mã vạch lô mới" rules={[{ required: true }]} style={{ width: 190 }}>
              <Input />
            </Form.Item>
            <Form.Item name="quantity" label="Số lượng nhập" rules={[{ required: true }]} style={{ width: 120 }}>
              <InputNumber min={1} style={{ width: '100%' }} />
            </Form.Item>
            <Form.Item name="manufactureDate" label="Ngày sản xuất" style={{ width: 140 }}>
              <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
            </Form.Item>
            <Form.Item name="expiryDate" label="Hạn sử dụng" style={{ width: 140 }}>
              <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
            </Form.Item>
          </Space>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="importPrice" label="Giá nhập (VNĐ)" rules={[{ required: true }]} style={{ width: 150 }}>
              <InputNumber min={0} style={{ width: '100%' }} />
            </Form.Item>
            <Form.Item name="salePrice" label="Giá bán (VNĐ)" rules={[{ required: true }]} style={{ width: 150 }}>
              <InputNumber min={0} style={{ width: '100%' }} />
            </Form.Item>
            <Form.Item name="paidAmount" label="Trả ngay" style={{ width: 140 }}>
              <InputNumber min={0} style={{ width: '100%' }} />
            </Form.Item>
          </Space>
          <Form.Item name="note" label="Ghi chú"><Input /></Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
