import { convertLines, unitFactor } from '../components/UnitSelector';
import PendingVouchers from '../components/PendingVouchers';
import { useEffect, useMemo, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, DatePicker, Input, Space, Tag, Radio, Popconfirm, Switch, Descriptions, Alert, message, Typography, Divider } from 'antd';
import { PlusOutlined, PrinterOutlined, StopOutlined, EyeOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { SEARCHABLE_SELECT_PROPS, matchesSearch, renderRemainingLifeTag } from '../utils/search';

const { Title } = Typography;

export default function StockOutPage() {
  const { hasRole } = useAuth();
  const canCreate = hasRole('Admin', 'Warehouse');
  const canCancel = hasRole('Admin');
  const canRecordPayment = hasRole('Admin');
  const [draftVersion, setDraftVersion] = useState(0);
  const [list, setList] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [warehouses, setWarehouses] = useState([]);
  const [customers, setCustomers] = useState([]);
  const [products, setProducts] = useState([]);
  const [conversions, setConversions] = useState([]);
  const [batches, setBatches] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [detailModal, setDetailModal] = useState(null);
  const [selectedWarehouseId, setSelectedWarehouseId] = useState(null);
  const [exportMode, setExportMode] = useState('FEFO');
  const [form] = Form.useForm();

  // Keyed by productId (FEFO/FIFO) or batchId (MANUAL)
  const [entries, setEntries] = useState({});
  const [itemSearch, setItemSearch] = useState('');
  const [onlySelected, setOnlySelected] = useState(false);
  const [tablePage, setTablePage] = useState(1);
  const [tablePageSize, setTablePageSize] = useState(5);

  const loadOptions = async () => {
    const [wRes, cRes, pRes, bRes, convRes] = await Promise.all([
      client.get('/warehouses/options'),
      client.get('/customers/options'),
      client.get('/products/options'),
      client.get('/products/batches', { params: { inStockOnly: true } }),
      client.get('/purchaseorders/conversions'),
    ]);
    setWarehouses(wRes.data);
    setCustomers(cRes.data);
    setProducts(pRes.data);
    setBatches(bRes.data);
    setConversions(convRes.data);
  };

  const loadList = async () => {
    const { data } = await client.get('/stockouts', {
      params: { search: appliedSearch || undefined, page, pageSize },
    });
    setList(data.items);
    setTotalCount(data.totalCount);
  };

  const loadData = async () => {
    await Promise.all([loadList(), loadOptions()]);
  };

  useEffect(() => { loadOptions(); }, []);
  useEffect(() => { loadList(); }, [page, pageSize, appliedSearch]);

  const warehouseBatches = useMemo(
    () => batches.filter((b) => selectedWarehouseId && b.warehouseId === selectedWarehouseId && (b.availableQuantity ?? b.remainingQuantity) > 0),
    [batches, selectedWarehouseId],
  );

  const availableByProduct = useMemo(() => {
    const map = {};
    for (const b of warehouseBatches) {
      map[b.productId] = (map[b.productId] || 0) + Number(b.availableQuantity ?? b.remainingQuantity ?? 0);
    }
    return map;
  }, [warehouseBatches]);

  const updateEntry = (keyId, patch) => {
    setEntries((prev) => ({
      ...prev,
      [keyId]: { ...(prev[keyId] || {}), ...patch },
    }));
  };

  const changeEntryUnit = (keyId, productId, newUnitId) => {
    setEntries((prev) => {
      const cur = prev[keyId] || {};
      const oldFactor = unitFactor(productId, cur.inputUnitId, conversions);
      const newFactor = unitFactor(productId, newUnitId, conversions);
      const next = { ...cur, inputUnitId: newUnitId };
      if (cur.unitPrice != null) {
        next.unitPrice = Math.round((cur.unitPrice / oldFactor) * newFactor * 100) / 100;
      }
      return { ...prev, [keyId]: next };
    });
  };

  const selectedItems = useMemo(() => {
    if (exportMode === 'MANUAL') {
      return warehouseBatches
        .map((b) => ({ item: b, entry: entries[b.id] }))
        .filter(({ entry }) => entry && Number(entry.quantity) > 0);
    }
    return products
      .map((p) => ({ item: p, entry: entries[p.id] }))
      .filter(({ entry }) => entry && Number(entry.quantity) > 0);
  }, [exportMode, warehouseBatches, products, entries]);

  const filteredProducts = useMemo(() => {
    return products.filter((p) => {
      if (onlySelected && !(entries[p.id] && Number(entries[p.id].quantity) > 0)) return false;
      if (!itemSearch.trim()) return true;
      return matchesSearch(`${p.sku} ${p.name} ${p.unitName || ''}`, itemSearch);
    });
  }, [products, entries, onlySelected, itemSearch]);

  const filteredBatches = useMemo(() => {
    return warehouseBatches.filter((b) => {
      if (onlySelected && !(entries[b.id] && Number(entries[b.id].quantity) > 0)) return false;
      if (!itemSearch.trim()) return true;
      return matchesSearch(`${b.productSku || ''} ${b.productName} ${b.batchCode} ${b.barcode}`, itemSearch);
    });
  }, [warehouseBatches, entries, onlySelected, itemSearch]);

  const openCreateModal = () => {
    setSelectedWarehouseId(null);
    setExportMode('FEFO');
    setEntries({});
    setItemSearch('');
    setOnlySelected(false);
    setTablePage(1);
    form.resetFields();
    form.setFieldsValue({ exportDate: dayjs(), paidAmount: 0 });
    setModalOpen(true);
  };

  const handleCreate = async (values) => {
    try {
      if (selectedItems.length === 0) {
        message.error('Vui lòng nhập số lượng (> 0) cho ít nhất 1 mặt hàng xuất.');
        return;
      }

      const rawDetails = selectedItems.map(({ item, entry }) => {
        if (exportMode === 'MANUAL') {
          return {
            inventoryBatchId: item.id,
            inputUnitId: entry.inputUnitId,
            quantity: Number(entry.quantity),
            unitPrice: entry.unitPrice != null ? Number(entry.unitPrice) : item.salePrice,
          };
        }
        return {
          productId: item.id,
          inputUnitId: entry.inputUnitId,
          quantity: Number(entry.quantity),
          unitPrice: entry.unitPrice != null && entry.unitPrice !== '' ? Number(entry.unitPrice) : null,
        };
      });

      const payload = {
        warehouseId: values.warehouseId,
        customerId: values.customerId,
        exportDate: values.exportDate ? values.exportDate.toISOString() : null,
        dueDate: values.dueDate ? values.dueDate.toISOString() : null,
        paidAmount: values.paidAmount || 0,
        note: values.note,
        exportMode,
        details: convertLines(
          rawDetails,
          (d) => (exportMode === 'MANUAL' ? batches.find((b) => b.id === d.inventoryBatchId)?.productId : d.productId),
          conversions,
          ['unitPrice'],
        ),
      };
      await client.post('/stockouts', payload);
      message.success('Đã lưu phiếu xuất chờ duyệt.');
      setDraftVersion((v) => v + 1);
      setModalOpen(false);
      form.resetFields();
      setEntries({});
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || err.message || 'Lỗi tạo phiếu xuất');
    }
  };

  const handleCancelVoucher = async (id) => {
    try {
      const { data } = await client.post(`/stockouts/${id}/cancel`);
      message.success(data.message);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể hủy phiếu');
    }
  };

  const handlePrintPdf = async (id, code) => {
    try {
      const res = await client.get(`/stockouts/${id}/pdf`, { responseType: 'blob' });
      const href = URL.createObjectURL(res.data);
      const a = document.createElement('a');
      a.href = href;
      a.download = `${code}.pdf`;
      a.click();
      URL.revokeObjectURL(href);
    } catch {
      message.error('Lỗi tải PDF');
    }
  };

  const detailColumns = [
    { title: 'SKU', dataIndex: 'productSku', width: 85 },
    { title: 'Sản phẩm', dataIndex: 'productName' },
    { title: 'Mã lô', dataIndex: 'batchCode', width: 155 },
    { title: 'Mã vạch', dataIndex: 'barcode', width: 135 },
    { title: 'Ngày SX', dataIndex: 'manufactureDate', width: 100, render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '—' },
    { title: 'Hạn SD', dataIndex: 'expiryDate', width: 100, render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '—' },
    { title: 'Số lượng', dataIndex: 'quantity', align: 'right', width: 80 },
    { title: 'Đơn giá', dataIndex: 'unitPrice', align: 'right', render: formatCurrency },
    { title: 'Thành tiền', dataIndex: 'totalPrice', align: 'right', render: formatCurrency },
  ];

  const renderUnitCell = (keyId, productId) => {
    const p = products.find((x) => x.id === productId);
    if (!p) return '—';
    const alternatives = conversions.filter((c) => c.productId === productId);
    if (!alternatives.length) return <span>{p.unitName}</span>;
    const entry = entries[keyId] || {};
    return (
      <Select
        {...SEARCHABLE_SELECT_PROPS}
        size="small"
        style={{ width: 112 }}
        value={entry.inputUnitId || p.unitId}
        options={[
          { value: p.unitId, label: p.unitName },
          ...alternatives.map((c) => ({ value: c.unitId, label: `${c.unitName} ×${c.factor}` })),
        ]}
        onChange={(uid) => changeEntryUnit(keyId, productId, uid)}
      />
    );
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Phiếu Xuất Kho (FEFO / FIFO / Chọn Lô)</Title>
        <Space>
          <Input.Search
            placeholder="Tìm mã phiếu, KH..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
            allowClear
          />
          {canCreate && (
            <Button type="primary" icon={<PlusOutlined />} onClick={openCreateModal}>Tạo phiếu xuất</Button>
          )}
        </Space>
      </div>

      <PendingVouchers kind="PX" products={products} warehouses={warehouses} partners={customers}
        refreshKey={draftVersion} onChanged={loadData} />
      <h3 style={{ marginTop: 16 }}>Phiếu đã duyệt và đã hủy</h3>
      <Table
        dataSource={list}
        rowKey="id"
        pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })}
        expandable={{
          expandedRowRender: (r) => (
            <Table
              dataSource={r.details}
              rowKey="id"
              pagination={false}
              size="small"
              columns={detailColumns}
            />
          ),
        }}
        columns={[
          { title: 'Mã phiếu', dataIndex: 'code', width: 170 },
          { title: 'Ngày xuất', dataIndex: 'exportDate', render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          { title: 'Kho xuất', dataIndex: 'warehouseName' },
          { title: 'Khách hàng', dataIndex: 'customerName' },
          { title: 'Tổng tiền', dataIndex: 'totalAmount', align: 'right', render: formatCurrency },
          {
            title: 'Trạng thái',
            dataIndex: 'status',
            render: (s) => <Tag color={s === 'Cancelled' ? 'default' : 'green'}>{s === 'Cancelled' ? 'Đã hủy' : 'Đã duyệt'}</Tag>,
          },
          {
            title: 'Còn nợ',
            dataIndex: 'remainingDebt',
            align: 'right',
            render: (v, r) => (
              <Tag color={r.isOverdue ? 'red' : v > 0 ? 'orange' : 'green'}>
                {formatCurrency(v)} {r.isOverdue ? '(Quá hạn)' : ''}
              </Tag>
            ),
          },
          {
            title: 'Thao tác',
            width: 205,
            render: (_, r) => (
              <Space>
                <Button size="small" type="primary" ghost icon={<EyeOutlined />} onClick={() => setDetailModal(r)}>
                  Xem chi tiết
                </Button>
                <Button size="small" icon={<PrinterOutlined />} title="In phiếu PDF" onClick={() => handlePrintPdf(r.id, r.code)} />
                {canCancel && r.status !== 'Cancelled' && (
                  <Popconfirm title="Hủy phiếu xuất này và hoàn tồn kho?" onConfirm={() => handleCancelVoucher(r.id)}>
                    <Button size="small" danger icon={<StopOutlined />} title="Hủy phiếu" />
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]}
      />

      <Modal
        title={`Chi tiết lô đã xuất — ${detailModal?.code || ''}`}
        open={!!detailModal}
        onCancel={() => setDetailModal(null)}
        width={1000}
        footer={detailModal ? (
          <Space>
            <Button icon={<PrinterOutlined />} onClick={() => handlePrintPdf(detailModal.id, detailModal.code)}>In phiếu PDF</Button>
            <Button type="primary" onClick={() => setDetailModal(null)}>Đóng</Button>
          </Space>
        ) : null}
      >
        {detailModal && (
          <>
            <Descriptions bordered size="small" column={2} style={{ marginBottom: 12 }}>
              <Descriptions.Item label="Mã phiếu"><b>{detailModal.code}</b></Descriptions.Item>
              <Descriptions.Item label="Ngày xuất">{dayjs(detailModal.exportDate).format('DD/MM/YYYY HH:mm')}</Descriptions.Item>
              <Descriptions.Item label="Kho xuất">{detailModal.warehouseName}</Descriptions.Item>
              <Descriptions.Item label="Khách hàng">{detailModal.customerName}</Descriptions.Item>
              <Descriptions.Item label="Trạng thái">
                <Tag color={detailModal.status === 'Cancelled' ? 'default' : 'green'}>
                  {detailModal.status === 'Cancelled' ? 'Đã hủy' : 'Đã duyệt'}
                </Tag>
              </Descriptions.Item>
              <Descriptions.Item label="Tổng tiền / Còn nợ">
                <b>{formatCurrency(detailModal.totalAmount)}</b> / {formatCurrency(detailModal.remainingDebt)}
              </Descriptions.Item>
              <Descriptions.Item label="Ghi chú" span={2}>{detailModal.note || '—'}</Descriptions.Item>
            </Descriptions>
            <Table dataSource={detailModal.details} rowKey="id" pagination={false} size="small" columns={detailColumns} scroll={{ x: 860 }} />
          </>
        )}
      </Modal>

      <Modal
        title="Lập Phiếu Xuất Kho (Nhập số lượng trực tiếp trên bảng — chỉ lưu dòng SL > 0)"
        open={modalOpen}
        onCancel={() => setModalOpen(false)}
        onOk={() => form.submit()}
        width={1120}
        okText={`Lưu phiếu xuất (${selectedItems.length} dòng)`}
        cancelText="Hủy"
      >
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="warehouseId" label="Kho xuất" rules={[{ required: true, message: 'Chọn kho xuất' }]} style={{ width: 230 }}>
              <Select
                {...SEARCHABLE_SELECT_PROPS}
                placeholder="Chọn kho xuất"
                options={warehouses.map((w) => ({ value: w.id, label: w.name }))}
                onChange={(val) => {
                  setSelectedWarehouseId(val);
                  setEntries({});
                  setTablePage(1);
                }}
              />
            </Form.Item>
            <Form.Item name="customerId" label="Khách hàng" rules={[{ required: true, message: 'Chọn khách hàng' }]} style={{ width: 280 }}>
              <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Chọn khách hàng" options={customers.map((c) => ({ value: c.id, label: c.name }))} />
            </Form.Item>
            <Form.Item name="exportDate" label="Ngày xuất" style={{ width: 200 }}>
              <DatePicker showTime format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} />
            </Form.Item>
          </Space>

          <div style={{ marginBottom: 12 }}>
            <span style={{ marginRight: 12, fontWeight: 500 }}>Phương thức xuất lô:</span>
            <Radio.Group value={exportMode} onChange={(e) => {
              const nextMode = e.target.value;
              const wasManual = exportMode === 'MANUAL';
              const isManual = nextMode === 'MANUAL';
              setExportMode(nextMode);
              if (wasManual !== isManual) {
                setEntries({});
                setTablePage(1);
              }
            }}>
              <Radio.Button value="FEFO">Tự động FEFO (Hết hạn trước)</Radio.Button>
              <Radio.Button value="FIFO">Tự động FIFO (Nhập trước)</Radio.Button>
              <Radio.Button value="MANUAL">Chọn đích danh Lô / Mã vạch</Radio.Button>
            </Radio.Group>
          </div>

          <Divider orientation="left" style={{ margin: '8px 0 12px' }}>
            {exportMode === 'MANUAL' ? 'Danh sách lô hàng khả dụng trong kho' : 'Danh sách sản phẩm xuất kho'}
          </Divider>

          {!selectedWarehouseId ? (
            <Alert type="info" showIcon message="Vui lòng chọn Kho xuất trước để hiển thị tồn khả dụng của sản phẩm / lô hàng." style={{ marginBottom: 12 }} />
          ) : (
            <>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 10, flexWrap: 'wrap', gap: 8 }}>
                <Space wrap>
                  <Input.Search
                    placeholder={exportMode === 'MANUAL' ? 'Tìm theo sản phẩm, mã lô, mã vạch...' : 'Tìm nhanh sản phẩm theo SKU hoặc tên...'}
                    value={itemSearch}
                    onChange={(e) => { setItemSearch(e.target.value); setTablePage(1); }}
                    style={{ width: 320 }}
                    allowClear
                  />
                  <Space size={6}>
                    <Switch checked={onlySelected} onChange={(v) => { setOnlySelected(v); setTablePage(1); }} />
                    <span>Chỉ xem dòng đã nhập ({selectedItems.length})</span>
                  </Space>
                </Space>
                <Tag color="blue">Đã chọn: <b>{selectedItems.length}</b> dòng</Tag>
              </div>

              {exportMode === 'MANUAL' ? (
                <Table
                  dataSource={filteredBatches}
                  rowKey="id"
                  size="small"
                  scroll={{ x: 980 }}
                  pagination={{
                    current: tablePage,
                    pageSize: tablePageSize,
                    showSizeChanger: true,
                    pageSizeOptions: ['5', '10', '20'],
                    showTotal: (t) => `Tổng ${t} lô khả dụng`,
                    onChange: (p, ps) => { setTablePage(p); setTablePageSize(ps); },
                  }}
                  columns={[
                    { title: 'Sản phẩm', dataIndex: 'productName', width: 180 },
                    {
                      title: 'Mã lô / Mã vạch',
                      width: 175,
                      render: (_, b) => (
                        <div style={{ fontSize: 12 }}>
                          <div><b>{b.batchCode}</b></div>
                          <div style={{ color: '#666' }}>BC: {b.barcode}</div>
                        </div>
                      ),
                    },
                    {
                      title: 'Hạn SD / Vòng đời',
                      width: 135,
                      render: (_, b) => {
                        const lifeTag = renderRemainingLifeTag(b.remainingLifePercent, b.isExpired);
                        return (
                          <div style={{ fontSize: 12 }}>
                            <div>{b.expiryDate ? dayjs(b.expiryDate).format('DD/MM/YYYY') : 'Không HSD'}</div>
                            {lifeTag && <Tag color={lifeTag.color} style={{ fontSize: 11 }}>{lifeTag.text}</Tag>}
                          </div>
                        );
                      },
                    },
                    {
                      title: 'Tồn khả dụng',
                      width: 100,
                      align: 'right',
                      render: (_, b) => <Tag color="green">{b.availableQuantity ?? b.remainingQuantity}</Tag>,
                    },
                    { title: 'ĐVT', width: 120, render: (_, b) => renderUnitCell(b.id, b.productId) },
                    {
                      title: 'SL xuất',
                      width: 95,
                      render: (_, b) => (
                        <InputNumber
                          size="small"
                          min={0}
                          style={{ width: '100%' }}
                          placeholder="0"
                          value={entries[b.id]?.quantity ?? null}
                          onChange={(v) => updateEntry(b.id, { quantity: v, unitPrice: entries[b.id]?.unitPrice ?? b.salePrice })}
                        />
                      ),
                    },
                    {
                      title: 'Đơn giá xuất (VNĐ)',
                      width: 135,
                      render: (_, b) => (
                        <InputNumber
                          size="small"
                          min={0}
                          style={{ width: '100%' }}
                          placeholder={String(b.salePrice)}
                          value={entries[b.id]?.unitPrice ?? b.salePrice}
                          onChange={(v) => updateEntry(b.id, { unitPrice: v })}
                        />
                      ),
                    },
                  ]}
                />
              ) : (
                <Table
                  dataSource={filteredProducts}
                  rowKey="id"
                  size="small"
                  scroll={{ x: 860 }}
                  pagination={{
                    current: tablePage,
                    pageSize: tablePageSize,
                    showSizeChanger: true,
                    pageSizeOptions: ['5', '10', '20'],
                    showTotal: (t) => `Tổng ${t} sản phẩm (dữ liệu đã nhập được giữ khi tìm kiếm / chuyển trang)`,
                    onChange: (p, ps) => { setTablePage(p); setTablePageSize(ps); },
                  }}
                  columns={[
                    { title: 'SKU', dataIndex: 'sku', width: 90 },
                    { title: 'Tên sản phẩm', dataIndex: 'name', width: 230 },
                    {
                      title: 'Tồn khả dụng tại kho',
                      width: 145,
                      align: 'right',
                      render: (_, p) => {
                        const avail = availableByProduct[p.id] || 0;
                        return <Tag color={avail > 0 ? 'green' : 'default'}>{avail} {p.unitName}</Tag>;
                      },
                    },
                    { title: 'ĐVT', width: 120, render: (_, p) => renderUnitCell(p.id, p.id) },
                    {
                      title: 'SL xuất',
                      width: 100,
                      render: (_, p) => (
                        <InputNumber
                          size="small"
                          min={0}
                          style={{ width: '100%' }}
                          placeholder="0"
                          disabled={(availableByProduct[p.id] || 0) <= 0}
                          value={entries[p.id]?.quantity ?? null}
                          onChange={(v) => updateEntry(p.id, { quantity: v })}
                        />
                      ),
                    },
                    {
                      title: 'Đơn giá bán (để trống = theo giá lô)',
                      width: 185,
                      render: (_, p) => (
                        <InputNumber
                          size="small"
                          min={0}
                          style={{ width: '100%' }}
                          placeholder="Theo giá lô"
                          disabled={(availableByProduct[p.id] || 0) <= 0}
                          value={entries[p.id]?.unitPrice ?? null}
                          onChange={(v) => updateEntry(p.id, { unitPrice: v })}
                        />
                      ),
                    },
                  ]}
                />
              )}
            </>
          )}

          <Space style={{ width: '100%', marginTop: 14 }} size="middle" wrap>
            {canRecordPayment && (
              <Form.Item name="paidAmount" label="Khách trả ngay (VNĐ)">
                <InputNumber min={0} style={{ width: 200 }} />
              </Form.Item>
            )}
            <Form.Item name="dueDate" label="Hạn thanh toán công nợ">
              <DatePicker format="DD/MM/YYYY" style={{ width: 200 }} />
            </Form.Item>
            <Form.Item name="note" label="Ghi chú" style={{ width: 320 }}>
              <Input placeholder="Ghi chú phiếu xuất..." />
            </Form.Item>
          </Space>
        </Form>
      </Modal>
    </div>
  );
}
