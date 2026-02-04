import { Injectable, inject }              from '@angular/core';
import { HttpClient, HttpParams }           from '@angular/common/http';
import { Observable }                       from 'rxjs';
import { map }                             from 'rxjs/operators';
import { environment }                      from '../../../environments/environment';

export interface ApiResponse<T> {
  success: boolean;
  data:    T | null;
  error:   string | null;
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}`;

  get<T>(path: string, params?: Record<string, unknown>): Observable<ApiResponse<T>> {
    let httpParams = new HttpParams();
    if (params) {
      Object.entries(params).forEach(([k, v]) => {
        if (v !== null && v !== undefined)
          httpParams = httpParams.set(k, String(v));
      });
    }
    return this.http.get<ApiResponse<T>>(`${this.base}${path}`, { params: httpParams });
  }

  post<T>(path: string, body: unknown): Observable<ApiResponse<T>> {
    return this.http.post<ApiResponse<T>>(`${this.base}${path}`, body);
  }

  put<T>(path: string, body: unknown): Observable<ApiResponse<T>> {
    return this.http.put<ApiResponse<T>>(`${this.base}${path}`, body);
  }

  patch<T>(path: string, body: unknown): Observable<ApiResponse<T>> {
    return this.http.patch<ApiResponse<T>>(`${this.base}${path}`, body);
  }

  delete<T>(path: string): Observable<ApiResponse<T>> {
    return this.http.delete<ApiResponse<T>>(`${this.base}${path}`);
  }

  // Convenience: unwrap data
  getData<T>(path: string, params?: Record<string, unknown>): Observable<T> {
    return this.get<T>(path, params).pipe(map(r => r.data as T));
  }
}
