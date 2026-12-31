import { useEffect, useState } from 'react';
import { Table, Button, Select, DatePicker, Space, Typography, message } from 'antd';
import { FileExcelOutlined, FilePdfOutlined } from '@ant-design/icons';
import client, { formatCurrency } from '../api/client';
import { SEARCHABLE_SELECT_PROPS } from '../utils/search';

const { Title } = Typography;
const { RangePicker } = DatePicker;

export default function ReportsPage() {
  const [rows, setRows] = useState([]);
  const [warehouses, setWarehouses] = useState([]);
  const [warehouseId, setWarehouseId] = useState(null);
  const [dates, setDates] = useState(null);
  const [loading, setLoading] = useState(false);

  const loadReport = async () => {
    setLoading(true);
    try {
      const params = {
        warehouseId: warehouseId || undefined,
        fromDate: dates?.[0]?.format('YYYY-MM-DD'),
        toDate: dates?.[1]?.format('YYYY-MM-DD'),
      };
      const { data } = await client.get('/reports/inventory', { params });
      setRows(data);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    client.get('/warehouses/options').then((res) => setWarehouses(res.data));
  }, []);

  useEffect(() => {
    loadReport();
  }, [warehouseId, dates]);

  const downloadFile = async (url, filename) => {
    try {
      const params = {
        warehouseId: warehouseId || undefined,
        fromDate: dates?.[0]?.format('YYYY-MM-DD'),
        toDate: dates?.[1]?.format('YYYY-MM-DD'),
      };
      const res = await client.get(url, { params, responseType: 'blob' });
      const href = URL.createObjectURL(res.data);
      const a = document.createElement('a');
      a.href = href;
      a.download = filename;
      a.click();
      URL.revokeObjectURL(href);
    } catch {
      message.error('Lỗi xuất file');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Báo cáo Nhập - Xuất - Tồn theo kỳ</Title>
        <Space wrap>
          <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Tất cả kho" allowClear style={{ width: 180 }} value={warehouseId} onChange={setWarehouseId}
            options={warehouses.map((w) => ({ value: w.id, label: w.name }))} />
          <RangePicker value={dates} onChange={setDates} />
          <Button icon={<FileExcelOutlined />} onClick={() => downloadFile('/reports/inventory/export-excel', 'BaoCaoTonKho.xlsx')}>
            Xuất Excel Tồn kho
          </Button>
          <Button icon={<FilePdfOutlined />} onClick={() => downloadFile('/reports/inventory/export-pdf', 'BaoCaoTonKho.pdf')}>
            Xuất PDF Tồn kho
          </Button>
          <Button type="primary" icon={<FileExcelOutlined />} onClick={() => downloadFile('/reports/debts/export-excel', 'BaoCaoCongNo.xlsx')}>
            Xuất Excel Công nợ
          </Button>
        </Space>
      </div>

      <Table
        dataSource={rows}
        rowKey="productId"
        loading={loading}
        columns={[
          { title: 'SKU', dataIndex: 'sku', width: 90 },
          { title: 'Tên sản phẩm', dataIndex: 'name' },
          { title: 'Quy cách', dataIndex: 'specification' },
          { title: 'Loại', dataIndex: 'categoryName' },
          { title: 'ĐVT', dataIndex: 'unitName', width: 70 },
          { title: 'Tồn đầu kỳ', dataIndex: 'openingStock', align: 'right' },
          { title: 'Nhập kỳ', dataIndex: 'totalIn', align: 'right' },
          { title: 'Xuất kỳ', dataIndex: 'totalOut', align: 'right' },
          { title: 'Điều chỉnh', dataIndex: 'totalAdjust', align: 'right' },
          { title: 'Tồn cuối kỳ', dataIndex: 'closingStock', align: 'right', render: (v) => <b>{v}</b> },
          { title: 'Đang chuyển', dataIndex: 'inTransitStock', align: 'right', render: (v) => v > 0 ? <span style={{ color: '#1677ff', fontWeight: 600 }}>{v}</span> : 0 },
          { title: 'Giá trị tồn (theo giá lô)', dataIndex: 'stockValue', align: 'right', render: formatCurrency },
          { title: 'Giá trị đang chuyển', dataIndex: 'inTransitValue', align: 'right', render: formatCurrency },
        ]}
      />
    </div>
  );
}
