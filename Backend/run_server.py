"""Start the backend on 127.0.0.1:8000 (localhost only - SRS S-03)."""
import uvicorn

if __name__ == "__main__":
    uvicorn.run("app.main:app", host="127.0.0.1", port=8000, log_level="info")
