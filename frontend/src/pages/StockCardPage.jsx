import { useEffect, useState } from 'react';
import { Table, Select, Space, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import client from '../api/client';

const { Title } = Typography;

export default function StockCardPage() {
  const [entries, setEntries] = useState([]);
  const [warehouses, setWarehouses] = useState([]);
  const [products, setProducts] = useState([]);
  const [warehouseId, setWarehouseId] = useState(null);
  const [productId, setProductId] = useState(null);

  useEffect(() => {
    Promise.all([client.get('/warehouses'), client.get('/products')]).then(([w, p]) => {
      setWarehouses(w.data);
      setProducts(p.data);
    });
  }, []);

  useEffect(() => {
    client.get('/stockcard', { params: { warehouseId, productId } }).then((res) => setEntries(res.data));
  }, [warehouseId, productId]);

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Thẻ kho (Lịch sử biến động theo Lô)</Title>
        <Space>
          <Select placeholder="Tất cả kho" allowClear style={{ width: 180 }} value={warehouseId} onChange={setWarehouseId}
            options={warehouses.map((w) => ({ value: w.id, label: w.name }))} />
          <Select placeholder="Tất cả sản phẩm" allowClear style={{ width: 280 }} value={productId} onChange={setProductId}
            options={products.map((p) => ({ value: p.id, label: `${p.sku} - ${p.name}` }))} />
        </Space>
      </div>

      <Table
        dataSource={entries}
        rowKey="id"
        columns={[
          { title: 'Thời gian', dataIndex: 'createdAt', width: 145, render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          { title: 'Kho', dataIndex: 'warehouseName', width: 120 },
          { title: 'SKU', dataIndex: 'productSku', width: 80 },
          { title: 'Sản phẩm', dataIndex: 'productName' },
          { title: 'Mã lô', dataIndex: 'batchCode', width: 140 },
          { title: 'Mã vạch', dataIndex: 'barcode', width: 140 },
          {
            title: 'Loại GD',
            dataIndex: 'transactionType',
            width: 115,
            render: (t) => {
              const map = {
                IN: { color: 'green', label: 'Nhập kho' },
                OUT: { color: 'volcano', label: 'Xuất kho' },
                ADJUST: { color: 'blue', label: 'Kiểm kê' },
                TRANSFER_IN: { color: 'cyan', label: 'Nhận chuyển' },
                TRANSFER_OUT: { color: 'purple', label: 'Chuyển đi' },
                CANCEL_IN: { color: 'default', label: 'Hủy nhập' },
                CANCEL_OUT: { color: 'gold', label: 'Hủy xuất' },
                SALES_RETURN: { color: 'geekblue', label: 'Khách trả' },
                PURCHASE_RETURN: { color: 'magenta', label: 'Trả NCC' },
              };
              const info = map[t] || { color: 'default', label: t };
              return <Tag color={info.color}>{info.label}</Tag>;
            },
          },
          { title: 'Mã chứng từ', dataIndex: 'referenceCode', width: 150 },
          {
            title: 'Biến động',
            dataIndex: 'quantityChange',
            align: 'right',
            render: (v) => <b style={{ color: v >= 0 ? '#3f8600' : '#cf1322' }}>{v > 0 ? `+${v}` : v}</b>,
          },
          { title: 'Tồn lô sau GD', dataIndex: 'balanceAfter', align: 'right' },
        ]}
      />
    </div>
  );
}
