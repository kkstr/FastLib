import type { CheckResult } from './api'

export function CheckTable({ checks }: { checks: CheckResult[] }) {
  return (
    <table>
      <thead>
        <tr><th>Check</th><th>Expected</th><th>Measured</th><th /></tr>
      </thead>
      <tbody>
        {checks.map((c) => (
          <tr key={c.name} className={c.pass ? '' : 'fail'}>
            <td>{c.name}</td>
            <td>{c.expected}</td>
            <td>{c.actual}</td>
            <td>{c.pass ? 'OK' : 'FAIL'}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}
